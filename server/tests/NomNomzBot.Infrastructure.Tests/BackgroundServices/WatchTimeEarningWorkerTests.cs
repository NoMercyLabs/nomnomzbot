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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.BackgroundServices;

/// <summary>
/// Proves the watch-time payout: a viewer with a presence-confirmed session earns the WatchTime rule once per
/// full window, a second tick never pays a window twice, and an unconfirmed session or a stream that ended long
/// ago earns nothing.
/// </summary>
public sealed class WatchTimeEarningWorkerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");
    private static readonly Guid Viewer = Guid.Parse("0192a000-0000-7000-8000-0000000000d2");
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero));

    private sealed class GrantingGuard : IRunOnceGuard
    {
        public Task<IAsyncDisposable?> TryAcquireAsync(
            string resourceName,
            TimeSpan ttl,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IAsyncDisposable?>(new Lease());

        private sealed class Lease : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static (WatchTimeEarningWorker Worker, EventStoreTestDbContext Db) Build(
        SqliteTestDatabase database
    )
    {
        EventStoreTestDbContext db = database.NewContext();
        EventStoreTestUnitOfWork uow = new(db);
        RecordingEventBus bus = new();
        CurrencyAccountService accounts = new(db, new TenantSequenceAllocator(db), uow, bus, Clock);

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        services.AddSingleton<ICurrencyEarningService>(
            new CurrencyEarningService(db, accounts, bus, Clock)
        );
        services.AddSingleton<IRunOnceGuard>(new GrantingGuard());
        services.AddSingleton<TimeProvider>(Clock);
        WatchTimeEarningWorker worker = new(
            services.BuildServiceProvider(),
            Substitute.For<ILogger<WatchTimeEarningWorker>>()
        );
        return (worker, db);
    }

    private static async Task SeedRuleAsync(EventStoreTestDbContext db, int? windowSeconds)
    {
        db.CurrencyConfigs.Add(
            new()
            {
                BroadcasterId = Channel,
                CurrencyName = "points",
                IsEnabled = true,
                StartingBalance = 0,
            }
        );
        db.EarningRules.Add(
            new()
            {
                BroadcasterId = Channel,
                Source = EarningSource.WatchTime,
                IsEnabled = true,
                Rate = 10,
                UnitWindowSeconds = windowSeconds,
            }
        );
        db.Streams.Add(
            new()
            {
                Id = "s1",
                ChannelId = Channel,
                StartedAt = Clock.GetUtcNow().AddHours(-10),
            }
        );
        await db.SaveChangesAsync();
    }

    private static async Task<WatchSession> SeedSessionAsync(
        EventStoreTestDbContext db,
        long durationSeconds,
        bool presenceConfirmed = true
    )
    {
        WatchSession session = new()
        {
            BroadcasterId = Channel,
            ViewerProfileId = Guid.NewGuid(),
            ViewerUserId = Viewer,
            StreamId = "s1",
            StartedAt = Clock.GetUtcNow().UtcDateTime,
            DurationSeconds = durationSeconds,
            PresenceConfirmed = presenceConfirmed,
        };
        db.WatchSessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }

    private static Task<long> EarnedAsync(EventStoreTestDbContext db) =>
        db
            .CurrencyLedgerEntries.Where(entry =>
                entry.ViewerUserId == Viewer && entry.EntryType == CurrencyEntryType.EarnWatchTime
            )
            .SumAsync(entry => entry.Amount);

    [Fact]
    public async Task A_present_viewer_earns_the_rule_for_every_full_window()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (WatchTimeEarningWorker worker, EventStoreTestDbContext db) = Build(database);
        await SeedRuleAsync(db, windowSeconds: 60);
        await SeedSessionAsync(db, durationSeconds: 190);

        await worker.RunIterationAsync(CancellationToken.None);

        (await EarnedAsync(db)).Should().Be(30); // 3 full windows of 60s, rate 10
    }

    [Fact]
    public async Task A_second_tick_pays_only_the_new_windows()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (WatchTimeEarningWorker worker, EventStoreTestDbContext db) = Build(database);
        await SeedRuleAsync(db, windowSeconds: 60);
        WatchSession session = await SeedSessionAsync(db, durationSeconds: 190);
        await worker.RunIterationAsync(CancellationToken.None);

        await worker.RunIterationAsync(CancellationToken.None);
        (await EarnedAsync(db)).Should().Be(30); // same duration: nothing new

        session.DurationSeconds = 250;
        await db.SaveChangesAsync();
        await worker.RunIterationAsync(CancellationToken.None);
        (await EarnedAsync(db)).Should().Be(40); // window 4 only
    }

    [Fact]
    public async Task An_unconfirmed_session_earns_nothing()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (WatchTimeEarningWorker worker, EventStoreTestDbContext db) = Build(database);
        await SeedRuleAsync(db, windowSeconds: 60);
        await SeedSessionAsync(db, durationSeconds: 600, presenceConfirmed: false);

        await worker.RunIterationAsync(CancellationToken.None);

        (await EarnedAsync(db)).Should().Be(0);
    }

    [Theory]
    [InlineData(7, 0)]
    [InlineData(5, 100)]
    public async Task A_closed_session_is_paid_only_while_its_stream_ended_recently(
        int hoursSinceEnd,
        long expected
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (WatchTimeEarningWorker worker, EventStoreTestDbContext db) = Build(database);
        await SeedRuleAsync(db, windowSeconds: 60);
        WatchSession session = await SeedSessionAsync(db, durationSeconds: 600);
        session.StartedAt = Clock.GetUtcNow().UtcDateTime.AddHours(-9);
        session.EndedAt = session.StartedAt.AddSeconds(600);
        db.Streams.Single().EndedAt = Clock.GetUtcNow().AddHours(-hoursSinceEnd);
        await db.SaveChangesAsync();

        await worker.RunIterationAsync(CancellationToken.None);

        (await EarnedAsync(db)).Should().Be(expected);
    }

    [Fact]
    public async Task An_empty_window_uses_the_default_of_five_minutes()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        (WatchTimeEarningWorker worker, EventStoreTestDbContext db) = Build(database);
        await SeedRuleAsync(db, windowSeconds: null);
        await SeedSessionAsync(db, durationSeconds: 650);

        await worker.RunIterationAsync(CancellationToken.None);

        (await EarnedAsync(db)).Should().Be(20); // 2 windows of 300s
    }
}
