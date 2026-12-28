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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Carries out mass-ban batches, a bounded number of accounts at a time. A batch that holds while live is skipped for
/// as long as its channel is live and nobody approved it; it runs once the stream ends. Only the moderator's own
/// channel bans; every other (opted-in) channel restricts the account, and the reason never travels there
/// (WP-MOD-06, spec moderation.md 2026-12-12). Each call rides the requesting moderator's own token. Every target
/// is stamped as it is processed, so a restart resumes where it stopped.
/// </summary>
public sealed class MassBanExecutor
{
    private const int MaxErrorLength = 500;

    private const string MissingGrantReason =
        $"Missing required scope '{TwitchScopes.ModeratorManageSuspiciousUsers}'.";

    // Unfinished batches looked at per run; plenty for one sweep across every channel a moderator can hold.
    private const int MaxCandidates = 200;

    private readonly IApplicationDbContext _db;
    private readonly ITwitchModerationApi _moderation;
    private readonly IChannelAccessService _channelAccess;
    private readonly MassBanLiveChannels _liveChannels;
    private readonly IBuiltinResponseComposer _composer;
    private readonly IChatProvider _chat;
    private readonly IOutboundSanctionAccessor _sanctions;
    private readonly ITwitchTokenResolver _tokens;
    private readonly IScopeNotificationService _scopeNotices;
    private readonly TimeProvider _clock;
    private readonly ILogger<MassBanExecutor> _logger;

    public MassBanExecutor(
        IApplicationDbContext db,
        ITwitchModerationApi moderation,
        IChannelAccessService channelAccess,
        MassBanLiveChannels liveChannels,
        IBuiltinResponseComposer composer,
        IChatProvider chat,
        IOutboundSanctionAccessor sanctions,
        ITwitchTokenResolver tokens,
        IScopeNotificationService scopeNotices,
        TimeProvider clock,
        ILogger<MassBanExecutor> logger
    )
    {
        _tokens = tokens;
        _scopeNotices = scopeNotices;
        _db = db;
        _moderation = moderation;
        _channelAccess = channelAccess;
        _liveChannels = liveChannels;
        _composer = composer;
        _chat = chat;
        _sanctions = sanctions;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Issues at most <paramref name="maxBans"/> bans from the oldest batch allowed to run; returns how many.</summary>
    public async Task<int> RunAsync(int maxBans, CancellationToken ct = default)
    {
        Guid? batchId = await NextRunnableBatchAsync(ct);
        if (batchId is null)
            return 0;

        MassBanBatch batch = await _db
            .MassBanBatches.Include(b => b.Targets)
            .FirstAsync(b => b.Id == batchId, ct);

        DateTime now = _clock.GetUtcNow().UtcDateTime;
        List<MassBanBatchTarget> slice = [.. batch.Targets.Where(t => IsDue(t, now)).Take(maxBans)];
        // The recorded action and the server's own-channel finding must both say ban; anything else restricts.
        bool bansHere =
            batch.Action == MassBanAction.Ban && await IsOperatorsOwnChannelAsync(batch, ct);
        if (!bansHere && !await HoldsRestrictGrantAsync(batch.OperatorUserId, ct))
        {
            await StopForMissingGrantAsync(batch, ct);
            return 0;
        }

        KnownAccounts known = bansHere switch
        {
            true => new([], [], []),
            false => await LoadKnownAccountsAsync(batch, slice, ct),
        };

        // The worker has no HTTP request to inherit a sanction from; the moderator who asked for the batch
        // through moderation:ban is the basis, so every ban carries their id to the outbound guard.
        using (
            _sanctions.Begin(OutboundSanction.UserAction("moderation:ban", batch.OperatorUserId))
        )
        {
            foreach (MassBanBatchTarget target in slice)
            {
                if (known.LiftedByHand.Contains(target.TwitchUserId))
                    LeaveFree(target);
                else if (known.HeldByOthers.Contains(target.TwitchUserId))
                    target.NoteAsHeld(now);
                else
                    await BanAsync(batch, target, bansHere, known, ct);
                await _db.SaveChangesAsync(ct);
            }
        }

        if (batch.Targets.All(t => t.ProcessedAt != null))
            await CompleteAsync(batch, ct);

        return slice.Count;
    }

    private async Task<KnownAccounts> LoadKnownAccountsAsync(
        MassBanBatch batch,
        List<MassBanBatchTarget> slice,
        CancellationToken ct
    )
    {
        List<string> userIds = [.. slice.Select(target => target.TwitchUserId)];
        return new(
            await MassBanAccountFacts.LiftedByHandAsync(_db, batch.ChannelTwitchId, userIds, ct),
            await MassBanAccountFacts.RestrictedNowAsync(_db, batch.ChannelId, userIds, ct),
            await MassBanHandOver.FindPlacedByOthersAsync(
                _db,
                batch.Id,
                (batch.ChannelTwitchId, MassBanAction.Restrict),
                userIds,
                ct
            )
        );
    }

    // A moderator of this channel gave the account a second chance; the list does not take that back.
    private void LeaveFree(MassBanBatchTarget target)
    {
        target.Error = MassBanTargetMark.LiftedByHand;
        target.NextAttemptAt = null;
        target.ProcessedAt = _clock.GetUtcNow().UtcDateTime;
    }

    /// <summary>
    /// What was known in the channel before the list came. <see cref="HeldByOthers"/> are the accounts another list
    /// or nuke bans or restricts there.
    /// </summary>
    private sealed record KnownAccounts(
        HashSet<string> LiftedByHand,
        HashSet<string> Restricted,
        HashSet<string> HeldByOthers
    );

    // A target waiting out its retry backoff is not due yet.
    private static bool IsDue(MassBanBatchTarget target, DateTime now) =>
        target.ProcessedAt == null && (target.NextAttemptAt == null || target.NextAttemptAt <= now);

    // The oldest unfinished, undeclined batch that may run now: approved, never held, or its channel is offline.
    // A batch whose remaining targets all wait for a retry is passed over so it cannot stall the others.
    // When Twitch cannot say who is live, every held batch keeps waiting — holding is the safe side.
    private async Task<Guid?> NextRunnableBatchAsync(CancellationToken ct)
    {
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        var candidates = await _db
            .MassBanBatches.AsNoTracking()
            .Where(b => b.CompletedAt == null && b.DeclinedAt == null)
            .Where(b =>
                b.Targets.Any(t =>
                    t.ProcessedAt == null && (t.NextAttemptAt == null || t.NextAttemptAt <= now)
                ) || b.Targets.All(t => t.ProcessedAt != null)
            )
            .OrderBy(b => b.RequestedAt)
            .Take(MaxCandidates)
            .Select(b => new
            {
                b.Id,
                b.ChannelTwitchId,
                Held = b.HoldWhileLive && b.ApprovedAt == null,
            })
            .ToListAsync(ct);
        if (candidates.Count == 0)
            return null;

        List<string> heldChannels =
        [
            .. candidates.Where(c => c.Held).Select(c => c.ChannelTwitchId),
        ];
        HashSet<string>? live = null;
        if (heldChannels.Count > 0)
        {
            Result<HashSet<string>> lookup = await _liveChannels.FindLiveAsync(heldChannels, ct);
            if (lookup.IsSuccess)
                live = lookup.Value;
        }

        return candidates
            .FirstOrDefault(c => !c.Held || (live is not null && !live.Contains(c.ChannelTwitchId)))
            ?.Id;
    }

    // The own channel is the server's finding (the operator's tenant), never a field the request could set.
    private async Task<bool> IsOperatorsOwnChannelAsync(MassBanBatch batch, CancellationToken ct)
    {
        if (batch.ChannelId is not { } channelId)
            return false;
        Guid ownChannelId = await _channelAccess.ResolveOwnChannelAsync(
            batch.OperatorUserId.ToString(),
            ct
        );
        return ownChannelId != Guid.Empty && ownChannelId == channelId;
    }

    private Task<bool> HoldsRestrictGrantAsync(Guid operatorUserId, CancellationToken ct) =>
        _tokens.HasUserScopeAsync(operatorUserId, TwitchScopes.ModeratorManageSuspiciousUsers, ct);

    // Without the grant every call would fail the same way: no call is made, each of the moderator's open restrict
    // batches is closed with one reason, and the moderator hears it once in their own channel.
    private async Task StopForMissingGrantAsync(MassBanBatch batch, CancellationToken ct)
    {
        List<MassBanBatch> stopped = await _db
            .MassBanBatches.Include(b => b.Targets)
            .Where(b =>
                b.OperatorUserId == batch.OperatorUserId
                && b.CompletedAt == null
                && b.DeclinedAt == null
                && (b.Id == batch.Id || b.Action == MassBanAction.Restrict)
            )
            .ToListAsync(ct);
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        foreach (MassBanBatch open in stopped)
        {
            foreach (MassBanBatchTarget target in open.Targets.Where(t => t.ProcessedAt == null))
            {
                target.Error = MissingGrantReason;
                target.NextAttemptAt = null;
                target.ProcessedAt = now;
            }
            open.CompletedAt = now;
        }
        await _db.SaveChangesAsync(ct);
        _logger.LogWarning(
            "Mass ban by {Operator}: {Batches} restrict batches stopped, the Twitch grant {Scope} is missing",
            batch.OperatorUserId,
            stopped.Count,
            TwitchScopes.ModeratorManageSuspiciousUsers
        );
        await TellMissingGrantAsync(batch, stopped.Count, ct);
    }

    private async Task TellMissingGrantAsync(MassBanBatch batch, int channels, CancellationToken ct)
    {
        Guid ownChannelId = await _channelAccess.ResolveOwnChannelAsync(
            batch.OperatorUserId.ToString(),
            ct
        );
        if (ownChannelId == Guid.Empty)
            return;

        // The dashboard lists the gap with its grant button; the chat line points the moderator there.
        await _scopeNotices.RecordMissingScopeAsync(
            ownChannelId,
            TwitchScopes.ModeratorManageSuspiciousUsers,
            feature: null,
            ct
        );
        string message = await ComposeLineAsync(
            ownChannelId,
            BuiltinResponseSlots.MassBan.RestrictGrantMissing,
            new Dictionary<string, string>
            {
                ["massban.moderator"] = batch.OperatorDisplayName,
                ["massban.count"] = channels.ToString(CultureInfo.InvariantCulture),
            },
            ct
        );
        if (message.Length == 0 || !await _chat.SendMessageAsync(ownChannelId, message, ct))
            _logger.LogWarning(
                "Mass ban by {Operator}: the missing-grant line was not sent",
                batch.OperatorUserId
            );
    }

    private async Task BanAsync(
        MassBanBatch batch,
        MassBanBatchTarget target,
        bool bansHere,
        KnownAccounts known,
        CancellationToken ct
    )
    {
        Result ban = bansHere switch
        {
            true => await CallBanAsync(batch, target, ct),
            false => await CallRestrictAsync(batch, target, ct),
        };
        DateTime now = _clock.GetUtcNow().UtcDateTime;
        target.Attempts++;
        bool alreadyBanned = GuardedBan.IsAlreadyBanned(ban);
        if (ban.IsSuccess || alreadyBanned)
        {
            target.Banned = true;
            // Someone else's ban or restriction: taking this list back must leave it in place.
            target.Error = (alreadyBanned || known.Restricted.Contains(target.TwitchUserId)) switch
            {
                true => MassBanTargetMark.HeldBefore,
                false => null,
            };
            target.NextAttemptAt = null;
            target.ProcessedAt = now;
            return;
        }

        // The transport's message is only the status; Twitch's own sentence is the detail (2026-10-06).
        string error = string.IsNullOrEmpty(ban.ErrorDetail) switch
        {
            true => ban.ErrorMessage ?? "Twitch rejected the ban.",
            false => $"{ban.ErrorMessage} {ban.ErrorDetail}",
        };
        bool retry = MassBanRetryPolicy.IsTransient(ban);
        if (retry && target.Attempts < MassBanRetryPolicy.MaxAttempts)
        {
            target.Error = Truncate(error);
            target.NextAttemptAt = now + MassBanRetryPolicy.DelayAfter(target.Attempts);
            _logger.LogInformation(
                "Mass ban in {Channel}: {Target} will be retried (attempt {Attempt}): {Error}",
                batch.ChannelLogin,
                target.TwitchUserId,
                target.Attempts,
                target.Error
            );
            return;
        }

        target.Error = Truncate(
            retry ? $"Gave up after {target.Attempts} attempts: {error}" : error
        );
        target.NextAttemptAt = null;
        target.ProcessedAt = now;
        _logger.LogWarning(
            "Mass ban in {Channel}: {Target} was not banned: {Error}",
            batch.ChannelLogin,
            target.TwitchUserId,
            target.Error
        );
    }

    // A call that throws is a transport failure like any other: it is retried, never left to jam the batch.
    private async Task<Result<TwitchBanResult>> CallBanAsync(
        MassBanBatch batch,
        MassBanBatchTarget target,
        CancellationToken ct
    )
    {
        try
        {
            return await _moderation.BanAsOperatorUnlessProtectedAsync(
                _db,
                batch.ChannelId ?? Guid.Empty, // only an own-channel batch bans, and that names the channel
                batch.OperatorUserId,
                batch.ChannelTwitchId,
                target.TwitchUserId,
                target.Reason,
                ct
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return Result.Failure<TwitchBanResult>(ex.Message, TwitchErrorCodes.Transport);
        }
    }

    // Outside the own channel the account is only restricted, and the reason stays home (WP-MOD-06).
    private async Task<Result<TwitchSuspiciousUserStatus>> CallRestrictAsync(
        MassBanBatch batch,
        MassBanBatchTarget target,
        CancellationToken ct
    )
    {
        try
        {
            return await _moderation.RestrictAsOperatorUnlessProtectedAsync(
                _db,
                batch.OperatorUserId,
                batch.ChannelTwitchId,
                target.TwitchUserId,
                ct
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return Result.Failure<TwitchSuspiciousUserStatus>(
                ex.Message,
                TwitchErrorCodes.Transport
            );
        }
    }

    private static string Truncate(string error) =>
        error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;

    // Only a chat that was asked hears how it ended; a channel that never heard of the batch gets no message.
    private async Task CompleteAsync(MassBanBatch batch, CancellationToken ct)
    {
        batch.CompletedAt = _clock.GetUtcNow().UtcDateTime;
        await _db.SaveChangesAsync(ct);
        if (batch.NoticeSentAt is null || batch.ChannelId is not { } channelId)
            return;

        int banned = batch.Targets.Count(t => t.Banned);
        string slot = (batch.Action == MassBanAction.Ban) switch
        {
            true => BuiltinResponseSlots.MassBan.Completed,
            false => BuiltinResponseSlots.MassBan.CompletedRestrict,
        };
        string message = await ComposeLineAsync(
            channelId,
            slot,
            new Dictionary<string, string>
            {
                ["massban.banned"] = banned.ToString(CultureInfo.InvariantCulture),
                ["massban.count"] = batch.Targets.Count.ToString(CultureInfo.InvariantCulture),
            },
            ct
        );
        if (message.Length == 0 || !await _chat.SendMessageAsync(channelId, message, ct))
            _logger.LogWarning(
                "Mass ban in {Channel} finished ({Banned} banned) but the closing line was not sent",
                batch.ChannelLogin,
                banned
            );
    }

    private async Task<string> ComposeLineAsync(
        Guid channelId,
        string slot,
        Dictionary<string, string> variables,
        CancellationToken ct
    )
    {
        string personality =
            await _db
                .Channels.AsNoTracking()
                .Where(c => c.Id == channelId)
                .Select(c => c.Personality)
                .FirstOrDefaultAsync(ct)
            ?? PersonalityTone.Informative;
        return await _composer.ComposeAsync(
            new BuiltinResponseRequest
            {
                BroadcasterId = channelId,
                Personality = personality,
                BuiltinKey = BuiltinResponseSlots.MassBan.Key,
                Slot = slot,
                NeutralFallback =
                    ToneTemplateCatalog.ShippedTemplate(BuiltinResponseSlots.MassBan.Key, slot)
                    ?? string.Empty,
                Variables = variables,
            },
            ct
        );
    }
}
