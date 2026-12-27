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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Trust.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Trust;
using NomNomzBot.Domain.Trust.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The J.4/J.5 projections (moderation.md §3.8). The trust score REUSES the shared
/// <see cref="TrustScoreCalculator"/> (never a fork) — the moderation rollup feeds its
/// <c>TimeoutCount</c>/<c>BanCount</c> penalties. Heat is the complementary 0–100 recent-violation
/// pressure with exponential decay (half-life 24 h):
/// <c>heat = clamp(heat × 0.5^(Δt/24h) + delta, 0, 100)</c> — no negative accrual, and the threshold
/// event fires only on an UPWARD crossing of the channel's configured (automod) threshold.
/// </summary>
public sealed class ModerationProjectionService(
    IApplicationDbContext db,
    IModerationService moderation,
    ITrustPolicyService trustPolicy,
    IEventBus eventBus,
    TimeProvider clock,
    ILogger<ModerationProjectionService> logger,
    IUserIdentityService identities
) : IModerationProjectionService
{
    private const int DefaultHeatThreshold = 80;

    /// <summary>
    /// The §3.8 per-violation heat deltas (no negative accrual), read from the channel's
    /// <see cref="TrustPolicy"/> so an operator can retune what each offence costs.
    /// </summary>
    private static decimal HeatDeltaFor(string actionType, TrustPolicy policy) =>
        actionType switch
        {
            "ban" => policy.HeatDeltaBan,
            "timeout" => policy.HeatDeltaTimeout,
            "automod_denied" => policy.HeatDeltaAutoModDenied,
            // The rest is history only: heat can end in an automatic timeout.
            _ => 0m,
        };

    public async Task<Result> ApplyActionAsync(
        Guid broadcasterId,
        string subjectTwitchUserId,
        string actionType,
        DateTime occurredAtUtc,
        string? moderatorTwitchUserId = null,
        string? moderatorDisplayName = null,
        string? reason = null,
        int? durationSeconds = null,
        string? subjectProvider = null,
        CancellationToken ct = default
    )
    {
        string provider = ProviderOrDefault(subjectProvider);
        if (string.IsNullOrEmpty(subjectTwitchUserId))
            return Result.Success(); // anonymous/unattributed action — nothing to project

        Guid? subjectUserId = await ResolveSubjectAsync(provider, subjectTwitchUserId, ct);
        if (subjectUserId is null)
        {
            logger.LogDebug(
                "Moderation projection: no local user for Twitch id {TwitchUserId}; skipping",
                subjectTwitchUserId
            );
            return Result.Success();
        }

        UserModerationHistory history = await UpsertHistoryAsync(
            broadcasterId,
            subjectUserId.Value,
            subjectTwitchUserId,
            actionType,
            occurredAtUtc,
            ct
        );

        Guid? moderatorUserId = string.IsNullOrEmpty(moderatorTwitchUserId) switch
        {
            true => null,
            false => await ResolveUserIdAsync(provider, moderatorTwitchUserId, ct),
        };

        db.ModerationHistoryEntries.Add(
            new()
            {
                BroadcasterId = broadcasterId,
                SubjectUserId = subjectUserId.Value,
                SubjectTwitchUserId = subjectTwitchUserId,
                Provider = provider,
                ActionType = actionType,
                ModeratorUserId = moderatorUserId,
                ModeratorTwitchUserId = moderatorTwitchUserId,
                ModeratorDisplayName = moderatorDisplayName,
                Reason = reason,
                DurationSeconds = durationSeconds,
                OccurredAt = occurredAtUtc,
            }
        );

        TrustPolicy policy = await trustPolicy.GetAsync(broadcasterId, ct);
        await RecomputeAsync(
            broadcasterId,
            subjectUserId.Value,
            subjectTwitchUserId,
            history,
            HeatDeltaFor(actionType, policy),
            occurredAtUtc,
            policy,
            provider,
            ct
        );
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> ApplyDeletionAsync(
        Guid broadcasterId,
        string messageId,
        DateTime occurredAtUtc,
        string? moderatorTwitchUserId = null,
        string? moderatorDisplayName = null,
        CancellationToken ct = default
    )
    {
        ChatMessage? message = await db
            .ChatMessages.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                m => m.Id == messageId && m.BroadcasterId == broadcasterId && m.Kind == "message",
                ct
            );
        if (message is null)
            return Result.Success();

        // The first deletion time is what every later report of the same line is matched on. Kick
        // reports no deletion, so its line has one report only, and a mark would add a strike.
        if (message.DeletedAt is null && message.Provider != AuthEnums.Platform.Kick)
        {
            message.DeletedAt = occurredAtUtc;
            await db.SaveChangesAsync(ct);
        }
        DateTime deletedAt = message.DeletedAt ?? occurredAtUtc;

        ModerationHistoryEntry? counted = await db.ModerationHistoryEntries.FirstOrDefaultAsync(
            e =>
                e.BroadcasterId == broadcasterId
                && e.SubjectTwitchUserId == message.UserId
                && e.ActionType == ModerationHistoryEntryKinds.DeleteMessage
                && e.OccurredAt == deletedAt,
            ct
        );
        if (counted is null)
            return await ApplyActionAsync(
                broadcasterId,
                message.UserId,
                ModerationHistoryEntryKinds.DeleteMessage,
                deletedAt,
                moderatorTwitchUserId,
                moderatorDisplayName,
                subjectProvider: message.Provider,
                ct: ct
            );

        if (counted.ModeratorDisplayName is null && moderatorDisplayName is not null)
        {
            counted.ModeratorTwitchUserId = moderatorTwitchUserId;
            counted.ModeratorDisplayName = moderatorDisplayName;
            await db.SaveChangesAsync(ct);
        }
        return Result.Success();
    }

    public async Task<Result> AcknowledgeWarningAsync(
        Guid broadcasterId,
        string subjectTwitchUserId,
        DateTime acknowledgedAtUtc,
        string? subjectProvider = null,
        CancellationToken ct = default
    )
    {
        string provider = ProviderOrDefault(subjectProvider);
        if (string.IsNullOrEmpty(subjectTwitchUserId))
            return Result.Success();

        Guid? subjectUserId = await ResolveUserIdAsync(provider, subjectTwitchUserId, ct);
        if (subjectUserId is null)
            return Result.Success();

        List<ModerationHistoryEntry> openWarnings = await db
            .ModerationHistoryEntries.Where(e =>
                e.BroadcasterId == broadcasterId
                && e.SubjectUserId == subjectUserId.Value
                && e.ActionType == ModerationHistoryEntryKinds.Warn
                && e.AcknowledgedAt == null
                && e.OccurredAt <= acknowledgedAtUtc
            )
            .ToListAsync(ct);
        ModerationHistoryEntry? warning = openWarnings
            .OrderByDescending(e => e.OccurredAt)
            .FirstOrDefault();

        if (warning is not null)
            warning.AcknowledgedAt = acknowledgedAtUtc;
        else
            db.ModerationHistoryEntries.Add(
                new()
                {
                    BroadcasterId = broadcasterId,
                    SubjectUserId = subjectUserId.Value,
                    SubjectTwitchUserId = subjectTwitchUserId,
                    Provider = provider,
                    ActionType = ModerationHistoryEntryKinds.WarningAcknowledged,
                    OccurredAt = acknowledgedAtUtc,
                    AcknowledgedAt = acknowledgedAtUtc,
                }
            );

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> RecomputeTrustAsync(
        Guid broadcasterId,
        Guid subjectUserId,
        CancellationToken ct = default
    )
    {
        UserModerationHistory? history = await db.UserModerationHistories.FirstOrDefaultAsync(
            h => h.BroadcasterId == broadcasterId && h.SubjectUserId == subjectUserId,
            ct
        );
        if (history is null)
            return Result.Failure("No moderation history for this user.", "NOT_FOUND");

        await RecomputeAsync(
            broadcasterId,
            subjectUserId,
            history.SubjectTwitchUserId,
            history,
            heatDelta: 0m,
            clock.GetUtcNow().UtcDateTime,
            await trustPolicy.GetAsync(broadcasterId, ct),
            AuthEnums.Platform.Twitch,
            ct
        );
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public async Task<Result> RebuildAsync(Guid broadcasterId, CancellationToken ct = default)
    {
        // Wipe and refill from the recorded actions — the projections are rebuildable by contract.
        List<UserModerationHistory> oldHistories = await db
            .UserModerationHistories.Where(h => h.BroadcasterId == broadcasterId)
            .ToListAsync(ct);
        List<UserTrustScore> oldScores = await db
            .UserTrustScores.Where(s => s.BroadcasterId == broadcasterId)
            .ToListAsync(ct);
        foreach (UserModerationHistory h in oldHistories)
            db.UserModerationHistories.Remove(h);
        foreach (UserTrustScore s in oldScores)
            db.UserTrustScores.Remove(s);
        // Flush the wipe BEFORE refilling — otherwise the upserts find the deleted-state tracked rows,
        // mutate them, and the final save deletes the "rebuilt" data with them.
        await db.SaveChangesAsync(ct);

        List<Domain.Platform.Entities.Record> records = await db
            .Records.Where(r =>
                r.BroadcasterId == broadcasterId
                && r.RecordType == ModerationActionRecord.RecordType
            )
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(ct);

        // Refill against a LOCAL identity map — mid-batch store queries cannot see unsaved adds.
        Dictionary<Guid, UserModerationHistory> rebuiltBySubject = new();
        Dictionary<Guid, string> providerBySubject = new();
        foreach (Domain.Platform.Entities.Record record in records)
        {
            RecordedAction? action;
            try
            {
                action = JsonSerializer.Deserialize<RecordedAction>(record.Data);
            }
            catch (JsonException)
            {
                continue; // a non-action or malformed row never poisons the rebuild
            }
            // Without a platform nobody knows whose action it is, so it never counts against a person.
            if (
                string.IsNullOrEmpty(action?.TargetUserId)
                || action.Provider is not { } actionProvider
            )
                continue;

            Guid? subjectUserId = await ResolveSubjectAsync(
                actionProvider,
                action.TargetUserId,
                ct
            );
            if (subjectUserId is null)
                continue;
            providerBySubject[subjectUserId.Value] = actionProvider;

            if (
                !rebuiltBySubject.TryGetValue(
                    subjectUserId.Value,
                    out UserModerationHistory? history
                )
            )
            {
                history = new()
                {
                    BroadcasterId = broadcasterId,
                    SubjectUserId = subjectUserId.Value,
                    SubjectTwitchUserId = action.TargetUserId,
                    FirstSeenAt = record.CreatedAt,
                };
                db.UserModerationHistories.Add(history);
                rebuiltBySubject[subjectUserId.Value] = history;
            }
            ApplyCounts(history, action.Action ?? "", record.CreatedAt);
        }
        await db.SaveChangesAsync(ct);

        // Heat is decayed, transient state — a rebuild restarts it at zero; trust re-derives from the rollup.
        List<UserModerationHistory> rebuilt = await db
            .UserModerationHistories.Where(h => h.BroadcasterId == broadcasterId)
            .ToListAsync(ct);
        // Resolved once for the whole rebuild — it is the same channel for every row.
        TrustPolicy rebuildPolicy = await trustPolicy.GetAsync(broadcasterId, ct);
        foreach (UserModerationHistory history in rebuilt)
            await RecomputeAsync(
                broadcasterId,
                history.SubjectUserId,
                history.SubjectTwitchUserId,
                history,
                heatDelta: 0m,
                clock.GetUtcNow().UtcDateTime,
                rebuildPolicy,
                ProviderOrDefault(providerBySubject.GetValueOrDefault(history.SubjectUserId)),
                ct
            );
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    // ─── Internals ───────────────────────────────────────────────────────────

    /// <summary>The stored provider, or Twitch when the row carries none.</summary>
    private static string ProviderOrDefault(string? provider) =>
        string.IsNullOrEmpty(provider) ? AuthEnums.Platform.Twitch : provider;

    // A person who erased their data is found by the mark that stayed, so this counts when they come back.
    private async Task<Guid?> ResolveSubjectAsync(
        string provider,
        string accountId,
        CancellationToken ct
    ) =>
        await ResolveUserIdAsync(provider, accountId, ct)
        ?? await PersonAccountRows
            .MarksOf(db, provider, [accountId])
            .OrderByDescending(mark => mark.DeletedAt)
            .Select(mark => (Guid?)mark.UserId)
            .FirstOrDefaultAsync(ct);

    private async Task<Guid?> ResolveUserIdAsync(
        string provider,
        string providerUserId,
        CancellationToken ct
    )
    {
        Result<Guid> resolved = await identities.ResolveUserAsync(
            provider,
            providerUserId,
            getOrCreate: false,
            ct
        );
        return resolved.IsSuccess ? resolved.Value : null;
    }

    private async Task<UserModerationHistory> UpsertHistoryAsync(
        Guid broadcasterId,
        Guid subjectUserId,
        string subjectTwitchUserId,
        string actionType,
        DateTime occurredAtUtc,
        CancellationToken ct
    )
    {
        UserModerationHistory? history = await db.UserModerationHistories.FirstOrDefaultAsync(
            h => h.BroadcasterId == broadcasterId && h.SubjectUserId == subjectUserId,
            ct
        );
        if (history is null)
        {
            history = new()
            {
                BroadcasterId = broadcasterId,
                SubjectUserId = subjectUserId,
                SubjectTwitchUserId = subjectTwitchUserId,
                FirstSeenAt = occurredAtUtc,
            };
            db.UserModerationHistories.Add(history);
        }

        ApplyCounts(history, actionType, occurredAtUtc);
        return history;
    }

    /// <summary>Bumps the J.4 rollup for one action — shared by the incremental path and the rebuild.</summary>
    private static void ApplyCounts(
        UserModerationHistory history,
        string actionType,
        DateTime occurredAtUtc
    )
    {
        switch (actionType)
        {
            case "ban":
                history.BanCount++;
                break;
            case "timeout":
                history.TimeoutCount++;
                break;
            case "warn":
                history.WarningCount++;
                break;
            case "delete_message":
                history.MessagesDeletedCount++;
                break;
        }
        history.LastActionAt = occurredAtUtc;
        history.LastActionType = actionType;
    }

    private async Task RecomputeAsync(
        Guid broadcasterId,
        Guid subjectUserId,
        string subjectTwitchUserId,
        UserModerationHistory history,
        decimal heatDelta,
        DateTime nowUtc,
        TrustPolicy policy,
        string subjectProvider,
        CancellationToken ct
    )
    {
        UserTrustScore? score = await db.UserTrustScores.FirstOrDefaultAsync(
            s => s.BroadcasterId == broadcasterId && s.SubjectUserId == subjectUserId,
            ct
        );
        if (score is null)
        {
            score = new()
            {
                BroadcasterId = broadcasterId,
                SubjectUserId = subjectUserId,
                SubjectTwitchUserId = subjectTwitchUserId,
            };
            db.UserTrustScores.Add(score);
        }

        // Trust: the SHARED calculator (never forked). The positive base signal is the subject's local
        // tenure (how long we have known them — User.CreatedAt); the rollup's TimeoutCount/BanCount are
        // the calculator's own violation penalties, so a punished viewer always scores below a clean one
        // of equal tenure. Richer community signals (follow age, sub/VIP) enrich this the same way later.
        // The Twitch broadcaster type (affiliate / partner) is the Helix value the user row already
        // caches. The YouTube verified flag is stored on the user from each live chat line.
        var subject = await db
            .Users.Where(u => u.Id == subjectUserId)
            .Select(u => new
            {
                u.CreatedAt,
                u.BroadcasterType,
                u.IsYouTubeChannelVerified,
            })
            .FirstOrDefaultAsync(ct);
        DateTime firstKnown = subject?.CreatedAt ?? default;
        double tenureMonths =
            firstKnown == default ? 0.0 : Math.Max(0.0, (nowUtc - firstKnown).TotalDays / 30.44);
        double trust = TrustScoreCalculator.Calculate(
            new()
            {
                AccountAgeMonths = tenureMonths,
                TwitchBroadcasterType = subject?.BroadcasterType ?? "",
                IsYouTubeChannelVerified = subject?.IsYouTubeChannelVerified ?? false,
                TimeoutCount = history.TimeoutCount,
                BanCount = history.BanCount,
            },
            policy
        );
        score.TrustScore = Math.Clamp((decimal)trust, 0m, 100m);

        // Heat: exponential decay since the last heat event, then the delta, clamped to [0, 100].
        decimal decayed = score switch
        {
            { LastHeatEventAt: { } last, HeatScore: > 0m } => score.HeatScore
                * (decimal)Math.Pow(0.5, (nowUtc - last).TotalHours / policy.HeatHalfLifeHours),
            _ => 0m,
        };
        decimal before = decayed;
        decimal after = Math.Clamp(decayed + heatDelta, 0m, 100m);
        score.HeatScore = after;
        if (heatDelta > 0m)
            score.LastHeatEventAt = nowUtc;
        score.ComputedAt = nowUtc;

        // The threshold event fires ONLY on the upward crossing.
        int threshold = await HeatThresholdAsync(broadcasterId, ct);
        if (before < threshold && after >= threshold)
            await eventBus.PublishAsync(
                new UserHeatThresholdCrossedEvent
                {
                    BroadcasterId = broadcasterId,
                    SubjectUserId = subjectUserId,
                    SubjectTwitchUserId = subjectTwitchUserId,
                    SubjectProvider = subjectProvider,
                    HeatScore = after,
                    Threshold = threshold,
                },
                ct
            );
    }

    /// <summary>The channel's configured heat threshold; stored configs predating the field read as the default.</summary>
    private async Task<int> HeatThresholdAsync(Guid broadcasterId, CancellationToken ct)
    {
        Result<AutomodConfigDto> config = await moderation.GetAutomodConfigAsync(
            broadcasterId.ToString(),
            ct
        );
        return (config is { IsSuccess: true, Value.HeatTimeoutThreshold: > 0 }) switch
        {
            true => config.Value.HeatTimeoutThreshold,
            false => DefaultHeatThreshold,
        };
    }

    /// <summary>The recorded action shape (the fields every writer of <c>moderation_action</c> rows shares).</summary>
    private sealed class RecordedAction
    {
        public string? Action { get; set; }
        public string? TargetUserId { get; set; }

        /// <summary>The platform the target lives on; absent on an old row where it is not known.</summary>
        public string? Provider { get; set; }
    }
}
