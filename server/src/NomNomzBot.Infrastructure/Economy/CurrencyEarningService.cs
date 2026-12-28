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
using NomNomzBot.Infrastructure.Platform;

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
    TimeProvider clock,
    IChannelRegistry? channels = null
) : ICurrencyEarningService
{
    // The rules and the wallets are the main channel's (D1). The role and the stream of a viewer are those of
    // the channel where the viewer earned, which can be the streamer's Kick or YouTube channel.

    /// <summary>The reason on every ledger entry the one-time history run writes.</summary>
    internal const string HistoryReason = "Earned earlier, paid from history";

    /// <summary>
    /// What one payment did. <see cref="Stop"/> says a later window of this viewer pays nothing too;
    /// <see cref="Refusal"/> is the answer of the ledger when it did not take the payment.
    /// </summary>
    private readonly record struct Payment(
        long Amount,
        bool Stop,
        Result<CurrencyLedgerEntryDto>? Refusal = null
    );

    /// <summary>What the windows of one viewer paid, and how many the ledger refused.</summary>
    private readonly record struct WindowsPaid(long Amount, int Refused);

    /// <summary>A watch window in the ledger: whose it is, its id and the moment it was full.</summary>
    private sealed record PaidWindow(Guid ViewerUserId, Guid EventId, DateTime At);

    /// <summary>What a cap leaves of an amount.</summary>
    private readonly record struct Headroom(long Amount, bool Capped);

    public async Task<Result<long>> ApplyEarningAsync(
        Guid broadcasterId,
        EarnRequest request,
        CancellationToken ct = default
    )
    {
        if (!Enum.TryParse(request.Source, ignoreCase: true, out EarningSource source))
            return Result.Success(0L); // unknown source → no-op

        Guid mainChannelId = await ConfigOwner.ResolveAsync(channels, db, broadcasterId, ct);
        EarningRule? rule = await LoadRuleAsync(mainChannelId, source, ct);
        if (rule is null)
            return Result.Success(0L); // missing/disabled → no-op

        if (
            !await MeetsRoleAsync(
                rule,
                broadcasterId,
                request.ViewerUserId,
                request.ViewerRoleLevel,
                ct
            )
        )
            return Result.Success(0L);

        // Idempotent per (source, EventId): an EventSub-sourced earn is applied at most once. An older version
        // paid into a wallet of the linked channel itself; that counts as paid too.
        CurrencyEntryType earnType = EarnEntryType(source);
        if (
            request.EventId is { } eventId
            && await db.CurrencyLedgerEntries.AnyAsync(
                e =>
                    (e.BroadcasterId == mainChannelId || e.BroadcasterId == broadcasterId)
                    && e.ViewerUserId == request.ViewerUserId
                    && e.EventId == eventId
                    && e.EntryType == earnType,
                ct
            )
        )
            return Result.Success(0L);

        Payment payment = await PayAsync(rule, broadcasterId, request, ct);
        return payment.Refusal switch
        {
            { } refusal => Result.Failure<long>(refusal.ErrorMessage, refusal.ErrorCode),
            _ => Result.Success(payment.Amount),
        };
    }

    public async Task<Result<IReadOnlyList<EarnResultDto>>> ApplyWatchTimeBatchAsync(
        Guid broadcasterId,
        WatchTimeBatchRequest request,
        CancellationToken ct = default
    )
    {
        Guid mainChannelId = await ConfigOwner.ResolveAsync(channels, db, broadcasterId, ct);
        EarningRule? rule = await LoadRuleAsync(mainChannelId, EarningSource.WatchTime, ct);
        List<PaidWindow> paidWindows = rule switch
        {
            null => [],
            _ => await LoadPaidWindowsAsync(mainChannelId, broadcasterId, request, ct),
        };
        ILookup<Guid, PaidWindow> paid = paidWindows.ToLookup(window => window.ViewerUserId);

        List<EarnResultDto> results = [];
        foreach (WatchTimeViewer viewer in request.Viewers)
        {
            WindowsPaid total = default;
            if (
                rule is not null
                && viewer.PresenceVerified
                && request.WindowSeconds > 0
                && viewer.PresentSeconds >= request.WindowSeconds
                && await MeetsRoleAsync(
                    rule,
                    broadcasterId,
                    viewer.ViewerUserId,
                    viewer.RoleLevel,
                    ct
                )
            )
                total = await PayWatchTimeAsync(
                    rule,
                    broadcasterId,
                    request,
                    viewer,
                    [.. paid[viewer.ViewerUserId]],
                    ct
                );
            results.Add(new(viewer.ViewerUserId, total.Amount, Capped: false, total.Refused));
        }
        return Result.Success<IReadOnlyList<EarnResultDto>>(results);
    }

    /// <summary>Pays every full window of the viewer that is not in the ledger yet.</summary>
    private async Task<WindowsPaid> PayWatchTimeAsync(
        EarningRule rule,
        Guid channelId,
        WatchTimeBatchRequest request,
        WatchTimeViewer viewer,
        List<PaidWindow> paid,
        CancellationToken ct
    )
    {
        int units = viewer.PresentSeconds / request.WindowSeconds;
        EarnRequest earn = new(
            viewer.ViewerUserId,
            nameof(EarningSource.WatchTime),
            units,
            EventId: null,
            viewer.RoleLevel,
            Context: null,
            EarnedAt: null,
            request.FromHistory
        );
        if (request.StreamId is null)
        {
            Payment all = await PayAsync(rule, channelId, earn, ct);
            return new(all.Amount, all.Refusal is null ? 0 : 1);
        }

        List<EarnRequest> open = OpenWindows(request, viewer, earn, units, paid);
        long total = 0;
        for (int index = 0; index < open.Count; index++)
        {
            Payment payment = await PayAsync(rule, channelId, open[index], ct);
            total += payment.Amount;
            if (payment.Refusal is not null)
                return new(total, Refused: open.Count - index);
            if (payment.Stop)
                break;
        }
        return new(total, Refused: 0);
    }

    /// <summary>
    /// The windows of the viewer that are not paid. A window paid under another id counts as paid when it covers
    /// a part of the same time: the stream may have had another row then.
    /// </summary>
    private static List<EarnRequest> OpenWindows(
        WatchTimeBatchRequest request,
        WatchTimeViewer viewer,
        EarnRequest earn,
        int units,
        List<PaidWindow> paid
    )
    {
        List<EarnRequest> windows =
        [
            .. Enumerable
                .Range(1, units)
                .Select(window =>
                    earn with
                    {
                        Units = 1,
                        EventId = WatchWindowId(
                            request.StreamId ?? "",
                            viewer.ViewerUserId,
                            window
                        ),
                        EarnedAt = viewer.StartedAt?.AddSeconds(
                            (double)window * request.WindowSeconds
                        ),
                    }
                ),
        ];
        HashSet<Guid?> ownIds = [.. windows.Select(window => window.EventId)];
        HashSet<Guid?> paidIds = [.. paid.Select(window => (Guid?)window.EventId)];
        List<DateTime> paidElsewhere =
        [
            .. paid.Where(window => !ownIds.Contains(window.EventId)).Select(window => window.At),
        ];
        TimeSpan length = TimeSpan.FromSeconds(request.WindowSeconds);
        return
        [
            .. windows.Where(window =>
                !paidIds.Contains(window.EventId)
                && !paidElsewhere.Exists(at => (at - window.EarnedAt)?.Duration() < length)
            ),
        ];
    }

    /// <summary>The paid windows of all viewers in the batch, read in one query.</summary>
    private async Task<List<PaidWindow>> LoadPaidWindowsAsync(
        Guid mainChannelId,
        Guid channelId,
        WatchTimeBatchRequest request,
        CancellationToken ct
    )
    {
        if (request.StreamId is null || request.Viewers.Count == 0)
            return [];

        // A window is booked after its session started. The day covers a start that a rebuild moved.
        DateTime since = request.Viewers.Any(viewer => viewer.StartedAt is null) switch
        {
            true => DateTime.MinValue,
            false => request
                .Viewers.Min(viewer => viewer.StartedAt.GetValueOrDefault())
                .AddDays(-1),
        };
        List<Guid> viewerIds = [.. request.Viewers.Select(viewer => viewer.ViewerUserId)];
        return await db
            .CurrencyLedgerEntries.Where(e =>
                (e.BroadcasterId == mainChannelId || e.BroadcasterId == channelId)
                && e.EntryType == CurrencyEntryType.EarnWatchTime
                && e.EventId != null
                && e.CreatedAt >= since
                && viewerIds.Contains(e.ViewerUserId)
            )
            .Select(e => new PaidWindow(e.ViewerUserId, e.EventId.GetValueOrDefault(), e.CreatedAt))
            .ToListAsync(ct);
    }

    private Task<EarningRule?> LoadRuleAsync(
        Guid broadcasterId,
        EarningSource source,
        CancellationToken ct
    ) =>
        db.EarningRules.FirstOrDefaultAsync(
            r =>
                r.BroadcasterId == broadcasterId
                && r.Source == source
                && r.IsEnabled
                && r.DeletedAt == null,
            ct
        );

    private async Task<bool> MeetsRoleAsync(
        EarningRule rule,
        Guid channelId,
        Guid viewerUserId,
        int? knownLevel,
        CancellationToken ct
    )
    {
        if (rule.MinRoleLevel is not { } minLevel)
            return true;
        int level = knownLevel ?? await ResolveStandingLevelAsync(channelId, viewerUserId, ct);
        return level >= minLevel;
    }

    /// <summary>Cuts the amount to the caps and posts it. The caller checked the rule and the role.</summary>
    private async Task<Payment> PayAsync(
        EarningRule rule,
        Guid channelId,
        EarnRequest request,
        CancellationToken ct
    )
    {
        long earned = rule.Rate * request.Units;
        if (earned <= 0)
            return new(0, Stop: true);

        CurrencyEntryType earnType = EarnEntryType(rule.Source);
        if (await IsChatPausedAsync(rule, request, earnType, ct))
            return new(0, Stop: false);

        Headroom window = await FitWindowCapAsync(rule, request, earnType, earned, ct);
        if (window.Amount <= 0)
            return new(0, Stop: false);
        Headroom stream = await FitStreamCapAsync(
            rule,
            channelId,
            request,
            earnType,
            window.Amount,
            ct
        );
        if (stream.Amount <= 0)
            return new(0, Stop: true);

        PostLedgerEntryCommand command = new(
            request.ViewerUserId,
            stream.Amount,
            earnType.ToString(),
            nameof(CurrencyLedgerSourceType.EarningRule),
            rule.Id,
            request.EventId,
            Reason: request.FromHistory ? HistoryReason : null,
            ActorUserId: null,
            IdempotencyKey: null,
            RelatedEntryId: null,
            request.EarnedAt
        );
        Result<CurrencyLedgerEntryDto> posted = request.FromHistory switch
        {
            true => await accounts.PostSilentLedgerEntryAsync(rule.BroadcasterId, command, ct),
            false => await accounts.PostLedgerEntryAsync(rule.BroadcasterId, command, ct),
        };
        // Already recorded: another caller paid this one. Any other failure (disabled, frozen, full wallet)
        // holds for the next window too.
        if (posted.IsFailure)
            return posted.ErrorCode switch
            {
                "ALREADY_RECORDED" => new(0, Stop: false),
                _ => new(0, Stop: true, posted),
            };

        if (!request.FromHistory)
            await eventBus.PublishAsync(
                new CurrencyEarnedEvent
                {
                    BroadcasterId = rule.BroadcasterId,
                    AccountId = posted.Value.AccountId,
                    ViewerUserId = request.ViewerUserId,
                    Source = rule.Source.ToString(),
                    Amount = stream.Amount,
                    Capped = window.Capped || stream.Capped,
                },
                ct
            );
        return new(stream.Amount, Stop: false);
    }

    /// <summary>
    /// A chat rule with seconds and no cap pays once per that many seconds. With a cap, the seconds are the
    /// window of the cap.
    /// </summary>
    private async Task<bool> IsChatPausedAsync(
        EarningRule rule,
        EarnRequest request,
        CurrencyEntryType earnType,
        CancellationToken ct
    )
    {
        if (
            rule.Source != EarningSource.ChatMessage
            || rule.PerWindowCap is not null
            || rule.UnitWindowSeconds is not { } seconds
            || seconds <= 0
        )
            return false;

        DateTime until = request.EarnedAt ?? clock.GetUtcNow().UtcDateTime;
        DateTime since = until.AddSeconds(-seconds);
        return await EarnedBy(rule.BroadcasterId, request.ViewerUserId, earnType)
            .AnyAsync(e => e.CreatedAt > since && e.CreatedAt <= until, ct);
    }

    private async Task<Headroom> FitWindowCapAsync(
        EarningRule rule,
        EarnRequest request,
        CurrencyEntryType earnType,
        long amount,
        CancellationToken ct
    )
    {
        if (rule is not { PerWindowCap: { } cap, UnitWindowSeconds: { } windowSeconds })
            return new(amount, Capped: false);

        IQueryable<CurrencyLedgerEntry> earned = EarnedBy(
            rule.BroadcasterId,
            request.ViewerUserId,
            earnType
        );
        DateTime until = request.EarnedAt ?? clock.GetUtcNow().UtcDateTime;
        DateTime since = until.AddSeconds(-windowSeconds);
        // A window that starts where the previous one ended does not count the points of that one.
        earned = request.EarnedAt switch
        {
            null => earned.Where(e => e.CreatedAt >= since),
            _ => earned.Where(e => e.CreatedAt > since && e.CreatedAt <= until),
        };
        return Fit(amount, cap - await earned.SumAsync(e => e.Amount, ct));
    }

    private async Task<Headroom> FitStreamCapAsync(
        EarningRule rule,
        Guid channelId,
        EarnRequest request,
        CurrencyEntryType earnType,
        long amount,
        CancellationToken ct
    )
    {
        if (rule.PerStreamCap is not { } cap)
            return new(amount, Capped: false);

        (DateTime Start, DateTime Next)? stream = await StreamOfAsync(
            channelId,
            request.EarnedAt,
            ct
        );
        if (stream is not { } period)
            return new(amount, Capped: false);

        DateTime start = period.Start;
        DateTime next = period.Next;
        long earned = await EarnedBy(rule.BroadcasterId, request.ViewerUserId, earnType)
            .Where(e => e.CreatedAt >= start && e.CreatedAt < next)
            .SumAsync(e => e.Amount, ct);
        return Fit(amount, cap - earned);
    }

    /// <summary>The stream at a past moment, or the current stream when there is no moment.</summary>
    private async Task<(DateTime Start, DateTime Next)?> StreamOfAsync(
        Guid broadcasterId,
        DateTime? earnedAt,
        CancellationToken ct
    )
    {
        if (earnedAt is { } at)
            return await EconomyStreamWindow.StreamAtAsync(db, broadcasterId, at, ct);
        DateTime? start = await EconomyStreamWindow.CurrentStreamStartAsync(db, broadcasterId, ct);
        return start switch
        {
            { } since => (since, DateTime.MaxValue),
            _ => null,
        };
    }

    private static Headroom Fit(long amount, long remaining) =>
        new(Math.Clamp(remaining, 0, amount), Capped: amount > remaining);

    private IQueryable<CurrencyLedgerEntry> EarnedBy(
        Guid broadcasterId,
        Guid viewerUserId,
        CurrencyEntryType earnType
    ) =>
        db.CurrencyLedgerEntries.Where(e =>
            e.BroadcasterId == broadcasterId
            && e.ViewerUserId == viewerUserId
            && e.EntryType == earnType
        );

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

    internal static CurrencyEntryType EarnEntryType(EarningSource source) =>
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
