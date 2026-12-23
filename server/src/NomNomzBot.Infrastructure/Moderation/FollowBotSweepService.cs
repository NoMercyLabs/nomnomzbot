// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>What one sweep did.</summary>
/// <param name="Examined">Accounts in the spike window.</param>
/// <param name="Flagged">Accounts with their own evidence (2+ agreeing indicators, no history).</param>
/// <param name="Blocked">Twitch blocks actually placed.</param>
/// <param name="Failed">Flagged accounts whose block Twitch refused; no row is kept for them.</param>
/// <param name="DryRun">Rows were recorded and no Twitch call was made.</param>
public sealed record FollowBotSweepOutcome(
    int Examined,
    int Flagged,
    int Blocked,
    int Failed,
    bool DryRun
);

/// <summary>
/// Turns a follow-spike window into per-account Twitch blocks and bans (spam-defense.md §L3.1 / SD9).
/// The spike chose the window; this type requires each account to produce its own evidence, writes one
/// <see cref="FollowBotBlock"/> per account under one batch id, bans each with reason "follow bot", and
/// reads the follow back.
/// </summary>
public sealed class FollowBotSweepService
{
    private const string TwitchBlockReason = "spam";
    private const string TwitchBanReason = "follow bot";
    private const string DefaultAvatarMarker = "user-default-pictures";
    private const int GetUsersBatch = 100;

    private readonly IApplicationDbContext _db;
    private readonly ITwitchUsersApi _twitchUsers;
    private readonly ITwitchModerationApi _moderation;
    private readonly ITwitchChannelsApi _channels;
    private readonly TimeProvider _time;
    private readonly ILogger<FollowBotSweepService> _logger;

    public FollowBotSweepService(
        IApplicationDbContext db,
        ITwitchUsersApi twitchUsers,
        ITwitchModerationApi moderation,
        ITwitchChannelsApi channels,
        TimeProvider time,
        ILogger<FollowBotSweepService> logger
    )
    {
        _db = db;
        _twitchUsers = twitchUsers;
        _moderation = moderation;
        _channels = channels;
        _time = time;
        _logger = logger;
    }

    public async Task<FollowBotSweepOutcome> SweepAsync(
        Guid broadcasterId,
        FollowSpikeWindow window,
        SpamDefenseSettings settings,
        CancellationToken ct = default
    )
    {
        bool observing =
            settings.DryRun
            || await SpamObservationWindow.IsActiveAsync(_db, _time, broadcasterId, ct);

        DateTime windowStart = window.Unexamined.Min(f => f.FollowedAt).UtcDateTime;
        List<string> ids = [.. window.Unexamined.Select(f => f.UserId)];
        HashSet<string> withHistory = await HistoryAsync(broadcasterId, ids, windowStart, ct);
        HashSet<string> moderators = await ModeratorsAsync(broadcasterId, ids, ct);
        Dictionary<string, TwitchUser> profiles = await ProfilesAsync(ids, ct);
        IReadOnlyDictionary<string, DateTime> strikes = await UpheldStrikes.LastAsync(
            _db,
            broadcasterId,
            AuthEnums.Platform.Twitch,
            ids,
            ct
        );
        DateTime sweptAt = _time.GetUtcNow().UtcDateTime;

        List<FollowCandidate> candidates =
        [
            .. window.Unexamined.Select(f =>
                CandidateFor(
                    f,
                    profiles.GetValueOrDefault(f.UserId),
                    withHistory.Contains(f.UserId),
                    TierOf(
                        f,
                        moderators.Contains(f.UserId),
                        UpheldStrikes.DaysSince(strikes, f.UserId, sweptAt),
                        settings
                    )
                )
            ),
        ];
        FollowBotBlockBatch batch = FollowBotTrack.Examine(candidates);

        DateTime now = _time.GetUtcNow().UtcDateTime;
        int blocked = 0;
        int failed = 0;
        foreach (FollowBotFinding finding in batch.Findings)
        {
            FollowObservation follow = window.Unexamined.First(f => f.UserId == finding.AccountId);
            // Checked before the block, so a protected account is neither acted on nor recorded.
            Result allowed = await ProtectedAccounts.EnsureNotProtectedAsync(
                _db,
                broadcasterId,
                AuthEnums.Platform.Twitch,
                finding.AccountId,
                "banned",
                ct
            );
            if (allowed.IsFailure)
            {
                LogRefused("ban", finding.AccountId, broadcasterId, allowed.ErrorMessage);
                continue;
            }

            if (!observing)
            {
                if (!await ActAsync(broadcasterId, finding.AccountId, ct))
                {
                    failed++;
                    continue;
                }
                blocked++;
            }

            _db.FollowBotBlocks.Add(
                new FollowBotBlock
                {
                    BroadcasterId = broadcasterId,
                    BatchId = window.BatchId,
                    SubjectPlatformUserId = finding.AccountId,
                    SubjectUsername = follow.Login,
                    Indicators = string.Join(',', finding.Indicators),
                    BatchExamined = window.WindowSize,
                    BlockedAt = now,
                    WasDryRun = observing,
                }
            );
        }

        await _db.SaveChangesAsync(ct);
        return new FollowBotSweepOutcome(
            batch.Examined,
            batch.Findings.Count,
            blocked,
            failed,
            observing
        );
    }

    // Block (drops the follow), ban with the reason, then read the follow back. A refused step is a failure.
    private async Task<bool> ActAsync(Guid broadcasterId, string accountId, CancellationToken ct)
    {
        Result block = await _twitchUsers.BlockUserAsync(
            broadcasterId,
            accountId,
            reason: TwitchBlockReason,
            ct: ct
        );
        if (block.IsFailure)
        {
            LogRefused("block", accountId, broadcasterId, block.ErrorMessage);
            return false;
        }

        Result<TwitchBanResult> ban = await _moderation.BanUnlessProtectedAsync(
            _db,
            broadcasterId,
            accountId,
            TwitchBanReason,
            ct
        );
        if (ban.IsFailure)
        {
            LogRefused("ban", accountId, broadcasterId, ban.ErrorMessage);
            return false;
        }

        Result<TwitchChannelFollower?> follow = await _channels.GetChannelFollowerAsync(
            broadcasterId,
            accountId,
            ct
        );
        if (follow is { IsSuccess: true, Value: not null })
            _logger.LogWarning(
                "Follow-bot account {Account} still follows {Channel} after block and ban",
                accountId,
                broadcasterId
            );
        return true;
    }

    private void LogRefused(string step, string accountId, Guid broadcasterId, string? error) =>
        _logger.LogWarning(
            "Follow-bot {Step} of {Account} in {Channel} failed: {Error}",
            step,
            accountId,
            broadcasterId,
            error
        );

    // Unknown age or profile is treated as "has a profile": a missing fact must never become evidence.
    private static FollowCandidate CandidateFor(
        FollowObservation follow,
        TwitchUser? profile,
        bool hasHistory,
        SpamTrustTier tier
    ) =>
        new(
            follow.UserId,
            follow.Login,
            profile is null ? double.MaxValue : (follow.FollowedAt - profile.CreatedAt).TotalHours,
            profile is null
                || profile.Description.Length > 0
                || !profile.ProfileImageUrl.Contains(DefaultAvatarMarker, StringComparison.Ordinal),
            FollowUnfollowCycles: 0,
            IsOnKnownBotList: false,
            Tier: tier,
            HasHistory: hasHistory
        );

    // Same ladder the message path uses. A follower has no chat here (history already excludes anyone who
    // has), so standing can only come from a seat in this channel; a moderator resolves above the shield.
    private static SpamTrustTier TierOf(
        FollowObservation follow,
        bool isModeratorHere,
        double daysSinceLastUpheldStrike,
        SpamDefenseSettings settings
    ) =>
        TrustTierLadder.Resolve(
            new AccountFacts
            {
                AccountAgeDays = 0,
                Follow = FollowState.Following,
                FollowAgeHours = 0,
                Username = follow.Login,
            },
            new ChannelParticipation
            {
                IsModeratorHere = isModeratorHere,
                DaysSinceLastUpheldStrike = daysSinceLastUpheldStrike,
            },
            new AccountRiskAssessment(1.0, [], IsSemiTrusted: false),
            settings.TrustThresholds
        );

    /// <summary>
    /// Accounts that are not strangers: any chat message anywhere on this instance, or an earlier follow
    /// of this channel.
    /// </summary>
    private async Task<HashSet<string>> HistoryAsync(
        Guid broadcasterId,
        List<string> ids,
        DateTime windowStart,
        CancellationToken ct
    )
    {
        List<string> chatted = await _db
            .ChatMessages.IgnoreQueryFilters()
            .WrittenByPeople()
            .Where(m => ids.Contains(m.UserId))
            .Select(m => m.UserId)
            .Distinct()
            .ToListAsync(ct);

        List<string?> followedBefore = await _db
            .ChannelEvents.IgnoreQueryFilters()
            .Where(e =>
                e.ChannelId == broadcasterId
                && e.Type == "channel.follow"
                && e.CreatedAt < windowStart
            )
            .Join(_db.Users, e => e.UserId, u => u.Id, (e, u) => u.TwitchUserId)
            .Where(t => ids.Contains(t!))
            .ToListAsync(ct);

        HashSet<string> history = [.. chatted];
        history.UnionWith(followedBefore.OfType<string>());
        return history;
    }

    private async Task<HashSet<string>> ModeratorsAsync(
        Guid broadcasterId,
        List<string> ids,
        CancellationToken ct
    )
    {
        List<string?> moderators = await _db
            .ChannelModerators.IgnoreQueryFilters()
            .Where(m => m.ChannelId == broadcasterId && m.DeletedAt == null)
            .Select(m => m.User.TwitchUserId)
            .Where(t => ids.Contains(t!))
            .ToListAsync(ct);
        return [.. moderators.OfType<string>()];
    }

    private async Task<Dictionary<string, TwitchUser>> ProfilesAsync(
        List<string> ids,
        CancellationToken ct
    )
    {
        Dictionary<string, TwitchUser> profiles = [];
        foreach (string[] chunk in ids.Chunk(GetUsersBatch))
        {
            Result<IReadOnlyList<TwitchUser>> lookup = await _twitchUsers.GetUsersByIdsAsync(
                chunk,
                ct
            );
            if (lookup.IsFailure)
                continue;
            foreach (TwitchUser user in lookup.Value)
                profiles[user.Id] = user;
        }
        return profiles;
    }
}
