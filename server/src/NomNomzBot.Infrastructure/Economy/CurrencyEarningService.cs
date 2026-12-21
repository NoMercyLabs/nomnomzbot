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

using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.Economy.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Applies earning rules to engagement events (economy.md §3.3) — credits currency through the ledger core.
/// Implements rule resolution, the role-level gate, idempotency per <c>(source, EventId)</c>, and both the
/// rolling per-window cap and the per-stream cap (each folded from the ledger; the new earn is clamped to the
/// remaining headroom). BonusConfig multipliers and anti-AFK presence (beyond the caller-supplied
/// <c>PresenceVerified</c>) are deferred — they depend on the bonus-multiplier schema and the presence
/// subsystem respectively.
/// </summary>
public sealed class CurrencyEarningService(
    IApplicationDbContext db,
    ICurrencyAccountService accounts,
    IEventBus eventBus,
    TimeProvider clock
) : ICurrencyEarningService
{
    public async Task<Result<long>> ApplyEarningAsync(
        Guid broadcasterId,
        EarnRequest request,
        CancellationToken ct = default
    )
    {
        if (!Enum.TryParse(request.Source, ignoreCase: true, out EarningSource source))
            return Result.Success(0L); // unknown source → no-op

        EarningRule? rule = await db.EarningRules.FirstOrDefaultAsync(
            r =>
                r.BroadcasterId == broadcasterId
                && r.Source == source
                && r.IsEnabled
                && r.DeletedAt == null,
            ct
        );
        if (rule is null)
            return Result.Success(0L); // missing/disabled → no-op

        if (rule.MinRoleLevel is { } minLevel)
        {
            int level =
                request.ViewerRoleLevel
                ?? await ResolveStandingLevelAsync(broadcasterId, request.ViewerUserId, ct);
            if (level < minLevel)
                return Result.Success(0L);
        }

        CurrencyEntryType earnType = EarnEntryType(source);

        // Idempotent per (source, EventId): an EventSub-sourced earn is applied at most once.
        if (
            request.EventId is { } eventId
            && await db.CurrencyLedgerEntries.AnyAsync(
                e =>
                    e.BroadcasterId == broadcasterId
                    && e.ViewerUserId == request.ViewerUserId
                    && e.EventId == eventId
                    && e.EntryType == earnType,
                ct
            )
        )
            return Result.Success(0L);

        long amount = rule.Rate * request.Units;
        if (amount <= 0)
            return Result.Success(0L);

        bool capped = false;
        if (rule is { PerWindowCap: { } windowCap, UnitWindowSeconds: { } windowSeconds })
        {
            DateTime since = clock.GetUtcNow().UtcDateTime.AddSeconds(-windowSeconds);
            long earnedInWindow = await db
                .CurrencyLedgerEntries.Where(e =>
                    e.BroadcasterId == broadcasterId
                    && e.ViewerUserId == request.ViewerUserId
                    && e.EntryType == earnType
                    && e.CreatedAt >= since
                )
                .SumAsync(e => e.Amount, ct);
            long remaining = windowCap - earnedInWindow;
            if (remaining <= 0)
                return Result.Success(0L);
            if (amount > remaining)
            {
                amount = remaining;
                capped = true;
            }
        }

        if (rule.PerStreamCap is { } streamCap)
        {
            DateTime? streamStart = await EconomyStreamWindow.CurrentStreamStartAsync(
                db,
                broadcasterId,
                ct
            );
            if (streamStart is { } since)
            {
                long earnedThisStream = await db
                    .CurrencyLedgerEntries.Where(e =>
                        e.BroadcasterId == broadcasterId
                        && e.ViewerUserId == request.ViewerUserId
                        && e.EntryType == earnType
                        && e.CreatedAt >= since
                    )
                    .SumAsync(e => e.Amount, ct);
                long remaining = streamCap - earnedThisStream;
                if (remaining <= 0)
                    return Result.Success(0L);
                if (amount > remaining)
                {
                    amount = remaining;
                    capped = true;
                }
            }
        }

        Result<CurrencyLedgerEntryDto> posted = await accounts.PostLedgerEntryAsync(
            broadcasterId,
            new(
                request.ViewerUserId,
                amount,
                earnType.ToString(),
                nameof(CurrencyLedgerSourceType.EarningRule),
                rule.Id,
                request.EventId,
                Reason: null,
                ActorUserId: null,
                IdempotencyKey: null
            ),
            ct
        );
        if (posted.IsFailure)
            return Result.Success(0L); // can't credit (disabled/frozen/at cap) → earned nothing

        await eventBus.PublishAsync(
            new CurrencyEarnedEvent
            {
                BroadcasterId = broadcasterId,
                AccountId = posted.Value.AccountId,
                ViewerUserId = request.ViewerUserId,
                Source = source.ToString(),
                Amount = amount,
                Capped = capped,
            },
            ct
        );
        return Result.Success(amount);
    }

    public async Task<Result<IReadOnlyList<EarnResultDto>>> ApplyWatchTimeBatchAsync(
        Guid broadcasterId,
        WatchTimeBatchRequest request,
        CancellationToken ct = default
    )
    {
        List<EarnResultDto> results = [];
        foreach (WatchTimeViewer viewer in request.Viewers)
        {
            long units = (viewer.PresenceVerified && request.WindowSeconds > 0) switch
            {
                true => viewer.PresentSeconds / request.WindowSeconds,
                false => 0,
            };
            if (units <= 0)
            {
                results.Add(new(viewer.ViewerUserId, 0, false));
                continue;
            }

            long total = 0;
            if (request.StreamId is null)
                total = await PayWatchTimeAsync(broadcasterId, viewer, units, null, ct);
            else
            {
                // One earn per window with a stable id: a later sweep over the same window pays nothing.
                for (
                    long window = Math.Max(1, units - MaxCatchUpWindows + 1);
                    window <= units;
                    window++
                )
                    total += await PayWatchTimeAsync(
                        broadcasterId,
                        viewer,
                        1,
                        WatchWindowId(request.StreamId, viewer.ViewerUserId, window),
                        ct
                    );
            }
            results.Add(new(viewer.ViewerUserId, total, false));
        }
        return Result.Success<IReadOnlyList<EarnResultDto>>(results);
    }

    /// <summary>Windows older than this are no longer re-checked each sweep (bounds the dedupe lookups).</summary>
    private const int MaxCatchUpWindows = 12;

    private async Task<long> PayWatchTimeAsync(
        Guid broadcasterId,
        WatchTimeViewer viewer,
        long units,
        Guid? eventId,
        CancellationToken ct
    )
    {
        Result<long> credited = await ApplyEarningAsync(
            broadcasterId,
            new(
                viewer.ViewerUserId,
                nameof(EarningSource.WatchTime),
                units,
                eventId,
                viewer.RoleLevel,
                Context: null
            ),
            ct
        );
        return credited.IsSuccess ? credited.Value : 0;
    }

    private static Guid WatchWindowId(string streamId, Guid viewerUserId, long window) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes($"watchtime:{streamId}:{viewerUserId}:{window}")));

    private async Task<int> ResolveStandingLevelAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CancellationToken ct
    ) =>
        await db
            .ChannelCommunityStandings.Where(s =>
                s.BroadcasterId == broadcasterId && s.UserId == viewerUserId
            )
            .Select(s => s.LevelValue)
            .FirstOrDefaultAsync(ct);

    private static CurrencyEntryType EarnEntryType(EarningSource source) =>
        source switch
        {
            EarningSource.ChatMessage => CurrencyEntryType.EarnChat,
            EarningSource.WatchTime => CurrencyEntryType.EarnWatchTime,
            EarningSource.Follow => CurrencyEntryType.EarnFollow,
            EarningSource.Subscription => CurrencyEntryType.EarnSubscription,
            EarningSource.GiftSubscription => CurrencyEntryType.EarnGiftSubscription,
            EarningSource.Cheer => CurrencyEntryType.EarnCheer,
            EarningSource.Raid => CurrencyEntryType.EarnRaid,
            EarningSource.Supporter => CurrencyEntryType.EarnSupporter,
            _ => CurrencyEntryType.EarnChat,
        };
}
