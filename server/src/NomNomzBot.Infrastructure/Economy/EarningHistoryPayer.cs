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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Economy.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.EventStore;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// The one-time run of one channel: rebuilds its watch sessions, then pays what viewers earned before the live
/// path paid it. It pays silently, with the event and window ids of the live path, so nothing is paid twice and
/// a run that stopped halfway can start again.
/// </summary>
public sealed class EarningHistoryPayer(
    IApplicationDbContext db,
    IProjectionRunner projections,
    JournaledDomainEventReader reader,
    IUserIdentityService identities,
    IUserService users,
    ICurrencyEarningService earning,
    TimeProvider clock,
    ILogger<EarningHistoryPayer> logger
)
{
    private const int JournalPageSize = 500;
    private const int ClaimsPerBatch = 100;
    private const int ViewersPerBatch = 25;
    private const string RecordedLive = "domain";
    private const string Imported = "import";

    /// <summary>An import and our own recording of one event are at most this far apart.</summary>
    private static readonly TimeSpan SameEventWithin = TimeSpan.FromSeconds(10);

    private static readonly List<string> PaidEventTypes =
    [
        nameof(NewSubscriptionEvent),
        nameof(ResubscriptionEvent),
        nameof(GiftSubscriptionEvent),
        nameof(CheerEvent),
        nameof(BitsUsedEvent),
    ];

    private readonly Dictionary<(string Provider, string Id), Guid?> _viewers = [];

    private sealed record Earned(EarningClaim Claim, string EventType, string Source, DateTime At);

    /// <summary>Runs the channel and logs one line. A failure means: not done, try again later.</summary>
    public async Task<Result> RunAsync(Guid broadcasterId, CancellationToken ct)
    {
        WatchSessionRebuildPlan sessions = await WatchSessionRebuildPlan.CreateAsync(
            db,
            broadcasterId,
            WatchSessionProjection.ActivityTypes,
            ct
        );
        ForgetTracked();
        Result<long> rebuilt = await projections.RebuildAsync("watch-session", broadcasterId, ct);
        if (rebuilt.IsFailure)
            return Result.Failure(rebuilt.ErrorMessage, rebuilt.ErrorCode);

        long before = await TotalBalanceAsync(broadcasterId, ct);
        int unreadable = 0;
        bool currencyOn = await db
            .CurrencyConfigs.IgnoreQueryFilters()
            .AnyAsync(config => config.BroadcasterId == broadcasterId && config.IsEnabled, ct);
        if (currencyOn)
        {
            unreadable = await PayEventsAsync(broadcasterId, ct);
            await PayWatchTimeAsync(broadcasterId, ct);
            await SetWalletsFromLedgerAsync(broadcasterId, ct);
        }

        await LogSummaryAsync(broadcasterId, sessions, before, unreadable, ct);
        return Result.Success();
    }

    private async Task<int> PayEventsAsync(Guid broadcasterId, CancellationToken ct)
    {
        List<EarningSource> on = await db
            .EarningRules.IgnoreQueryFilters()
            .Where(rule =>
                rule.BroadcasterId == broadcasterId && rule.IsEnabled && rule.DeletedAt == null
            )
            .Select(rule => rule.Source)
            .ToListAsync(ct);
        (List<Earned> found, int unreadable) = await ReadEarnedAsync(broadcasterId, ct);
        HashSet<Guid> paid = await LoadPaidEventsAsync(broadcasterId, ct);

        List<Earned> open =
        [
            .. WithoutDoubles(found, paid)
                .Where(earned => on.Contains(earned.Claim.Source))
                .OrderBy(earned => earned.At),
        ];
        foreach (Earned[] batch in open.Chunk(ClaimsPerBatch))
        {
            foreach (Earned earned in batch)
                await PayAsync(earned, ct);
            ForgetTracked();
        }
        return unreadable;
    }

    /// <summary>Every claim in the journal of the channel, and how many rows could not be read.</summary>
    private async Task<(List<Earned> Found, int Unreadable)> ReadEarnedAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        List<Earned> found = [];
        int unreadable = 0;
        long lastId = 0;
        while (true)
        {
            long after = lastId;
            List<EventJournal> page = await db
                .EventJournals.IgnoreQueryFilters()
                .AsNoTracking()
                .Where(row =>
                    row.Id > after
                    && row.BroadcasterId == broadcasterId
                    && PaidEventTypes.Contains(row.EventType)
                    && (row.Source == RecordedLive || row.Source == Imported)
                )
                .OrderBy(row => row.Id)
                .Take(JournalPageSize)
                .ToListAsync(ct);
            foreach (EventJournal row in page)
            {
                Result<IDomainEvent> read = await reader.ReadAsync(row, ct);
                if (read.IsFailure)
                {
                    unreadable++;
                    continue;
                }
                if (EngagementEarningClaims.From(read.Value) is not { } claim)
                    continue;
                EarningClaim own = claim with
                {
                    BroadcasterId = broadcasterId,
                    EventId = row.EventId,
                };
                found.Add(new(own, row.EventType, row.Source, row.OccurredAt));
            }
            if (page.Count < JournalPageSize)
                return (found, unreadable);
            lastId = page[^1].Id;
        }
    }

    /// <summary>
    /// Leaves out what is paid already. An imported claim that our own recording also holds counts as that one
    /// recording; when either of the two is paid, both are.
    /// </summary>
    private static IEnumerable<Earned> WithoutDoubles(List<Earned> found, HashSet<Guid> paid)
    {
        ILookup<(string EventType, string Provider, string Person), Earned> imported = Of(Imported);
        ILookup<(string EventType, string Provider, string Person), Earned> recorded = Of(
            RecordedLive
        );
        foreach (Earned earned in found)
        {
            bool isImport = earned.Source == Imported;
            List<Earned> twins =
            [
                .. (isImport ? recorded : imported)[KeyOf(earned)]
                    .Where(other => (other.At - earned.At).Duration() <= SameEventWithin),
            ];
            bool isPaid =
                paid.Contains(earned.Claim.EventId)
                || twins.Exists(twin => paid.Contains(twin.Claim.EventId));
            if (!isPaid && !(isImport && twins.Count > 0))
                yield return earned;
        }

        ILookup<(string EventType, string Provider, string Person), Earned> Of(string source) =>
            found.Where(earned => earned.Source == source).ToLookup(KeyOf);

        static (string EventType, string Provider, string Person) KeyOf(Earned earned) =>
            (earned.EventType, earned.Claim.Provider, earned.Claim.PlatformUserId);
    }

    private async Task<HashSet<Guid>> LoadPaidEventsAsync(Guid broadcasterId, CancellationToken ct)
    {
        List<Guid?> ids = await db
            .CurrencyLedgerEntries.IgnoreQueryFilters()
            .Where(entry =>
                entry.BroadcasterId == broadcasterId
                && entry.EventId != null
                && (
                    entry.EntryType == CurrencyEntryType.EarnSubscription
                    || entry.EntryType == CurrencyEntryType.EarnGiftSubscription
                    || entry.EntryType == CurrencyEntryType.EarnCheer
                )
            )
            .Select(entry => entry.EventId)
            .ToListAsync(ct);
        return [.. ids.OfType<Guid>()];
    }

    private async Task PayAsync(Earned earned, CancellationToken ct)
    {
        EarningClaim claim = earned.Claim;
        if (await ResolveViewerAsync(claim, ct) is not { } viewerUserId)
            return;
        await earning.ApplyEarningAsync(
            claim.BroadcasterId,
            new(
                viewerUserId,
                claim.Source.ToString(),
                claim.Units,
                claim.EventId,
                ViewerRoleLevel: null,
                Context: null,
                earned.At,
                FromHistory: true
            ),
            ct
        );
    }

    /// <summary>The user of a claim. A known user keeps the name they have now; the event holds an old one.</summary>
    private async Task<Guid?> ResolveViewerAsync(EarningClaim claim, CancellationToken ct)
    {
        (string Provider, string Id) key = (claim.Provider, claim.PlatformUserId);
        if (_viewers.TryGetValue(key, out Guid? cached))
            return cached;

        Result<Guid> known = await identities.ResolveUserAsync(
            claim.Provider,
            claim.PlatformUserId,
            getOrCreate: false,
            ct
        );
        Guid? viewer = known.IsSuccess ? known.Value : await CreateViewerAsync(claim, ct);
        _viewers[key] = viewer;
        return viewer;
    }

    private async Task<Guid?> CreateViewerAsync(EarningClaim claim, CancellationToken ct)
    {
        Result<UserDto> created = await users.GetOrCreateAsync(
            claim.PlatformUserId,
            claim.Login,
            claim.DisplayName,
            claim.Provider,
            ct
        );
        return created.IsSuccess && Guid.TryParse(created.Value.Id, out Guid id) ? id : null;
    }

    private async Task PayWatchTimeAsync(Guid broadcasterId, CancellationToken ct)
    {
        EarningRule? rule = await db
            .EarningRules.IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate =>
                    candidate.BroadcasterId == broadcasterId
                    && candidate.Source == EarningSource.WatchTime
                    && candidate.IsEnabled
                    && candidate.DeletedAt == null,
                ct
            );
        if (rule is null)
            return;

        DateTime now = clock.GetUtcNow().UtcDateTime;
        List<StreamSpan> streams = await StreamSpan.LoadAsync(db, broadcasterId, ct);
        foreach (StreamSpan stream in streams.Where(stream => stream.Start <= now))
        {
            WatchTimeBatchRequest? batch = await WatchTimeEarningBatches.ForStreamAsync(
                db,
                broadcasterId,
                stream,
                rule.UnitWindowSeconds,
                fromHistory: true,
                ct
            );
            if (batch is null)
                continue;
            foreach (WatchTimeViewer[] viewers in batch.Viewers.Chunk(ViewersPerBatch))
            {
                WatchTimeBatchRequest part = batch with { Viewers = viewers };
                await earning.ApplyWatchTimeBatchAsync(broadcasterId, part, ct);
                ForgetTracked();
            }
        }
    }

    // A wallet update of the live path that ran at the same moment may have missed a silent entry.
    private Task SetWalletsFromLedgerAsync(Guid broadcasterId, CancellationToken ct) =>
        db
            .CurrencyAccounts.IgnoreQueryFilters()
            .Where(account =>
                account.BroadcasterId == broadcasterId
                && db.CurrencyLedgerEntries.IgnoreQueryFilters()
                    .Any(entry =>
                        entry.AccountId == account.Id
                        && entry.Reason == CurrencyEarningService.HistoryReason
                    )
            )
            .ExecuteUpdateAsync(setters => setters.SetLedgerTotals(db), ct);

    private Task<long> TotalBalanceAsync(Guid broadcasterId, CancellationToken ct) =>
        db
            .CurrencyAccounts.IgnoreQueryFilters()
            .Where(account => account.BroadcasterId == broadcasterId)
            .SumAsync(account => account.Balance, ct);

    /// <summary>Counts from the ledger, so a run that was stopped and started again still reports it all.</summary>
    private async Task LogSummaryAsync(
        Guid broadcasterId,
        WatchSessionRebuildPlan sessions,
        long before,
        int unreadable,
        CancellationToken ct
    )
    {
        IQueryable<CurrencyLedgerEntry> paid = db
            .CurrencyLedgerEntries.IgnoreQueryFilters()
            .Where(entry =>
                entry.BroadcasterId == broadcasterId
                && entry.Reason == CurrencyEarningService.HistoryReason
            );
        var perSource = await paid.GroupBy(entry => entry.EntryType)
            .Select(group => new
            {
                Type = group.Key,
                Entries = group.Count(),
                Points = group.Sum(entry => entry.Amount),
            })
            .ToListAsync(ct);
        int viewers = await paid.Select(entry => entry.ViewerUserId).Distinct().CountAsync(ct);
        string sources = string.Join(
            ", ",
            perSource
                .OrderBy(source => source.Type)
                .Select(source => $"{source.Type} {source.Entries} entries {source.Points} points")
        );

        logger.LogInformation(
            "Earning history of channel {ChannelId}: paid [{Sources}] to {Viewers} viewers; all balances {Before} -> {After}; "
                + "watch sessions: {Rebuilt} rebuilt, {Kept} kept, {Clipped} clipped, {Matched} matched by time, "
                + "{WithoutStream} without a stream; {Unreadable} events not readable.",
            broadcasterId,
            sources,
            viewers,
            before,
            await TotalBalanceAsync(broadcasterId, ct),
            sessions.Count(WatchSessionFate.Rebuilt),
            sessions.Count(WatchSessionFate.Kept),
            sessions.Count(WatchSessionFate.Clipped),
            sessions.Count(WatchSessionFate.Matched),
            sessions.Count(WatchSessionFate.WithoutStream),
            unreadable
        );
    }

    // Each payment leaves its rows on the context; a long run gets slower with every one it keeps.
    private void ForgetTracked()
    {
        if (db is DbContext context)
            context.ChangeTracker.Clear();
    }
}
