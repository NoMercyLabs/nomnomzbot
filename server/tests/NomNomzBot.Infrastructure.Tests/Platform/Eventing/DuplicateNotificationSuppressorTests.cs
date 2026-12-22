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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.EventStore;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing;

/// <summary>
/// The semantic dedupe counts per subscription: a real repeat arrives on the same subscription and fans out,
/// a copy of the same event from a second subscription does not. Runs on the real IdempotencyKeys table.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class DuplicateNotificationSuppressorTests : IDisposable
{
    private const string Cheer = """{"user_id":"1234","message":"Cheer1 again","bits":1}""";
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000e1");
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 17, 41, 23, TimeSpan.Zero);
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"nomnomz_semantic_dedupe_{Guid.NewGuid():N}.db"
    );

    private string ConnectionString => $"Data Source={_dbPath};Default Timeout=90;Pooling=False";

    public void Dispose()
    {
        using (SqliteConnection ownPool = new(ConnectionString))
            SqliteConnection.ClearPool(ownPool);

        foreach (string path in new[] { _dbPath, $"{_dbPath}-wal", $"{_dbPath}-shm" })
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private async Task<EventStoreTestDbContext> NewContextAsync()
    {
        EventStoreTestDbContext db = new(
            new DbContextOptionsBuilder<EventStoreTestDbContext>()
                .UseSqlite(ConnectionString)
                .Options
        );
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    [Theory]
    [InlineData("AAAA", 4)] // four real cheers on one subscription
    [InlineData("AB", 1)] // one event through two subscriptions
    [InlineData("ABAB", 2)]
    [InlineData("BAAB", 2)]
    [InlineData("ABBB", 3)] // A goes away, B delivers two more real events
    public async Task Deliveries_fan_out_as_often_as_one_subscription_delivered(
        string subscriptionOrder,
        int expectedFanOuts
    )
    {
        await using EventStoreTestDbContext db = await NewContextAsync();
        DuplicateNotificationSuppressor suppressor = new(db);

        List<bool> fanOuts = [];
        foreach (char subscription in subscriptionOrder)
            fanOuts.Add(
                await suppressor.TryClaimAsync(
                    Channel,
                    "channel.cheer",
                    $"subscription-{subscription}",
                    Cheer,
                    Start,
                    Window
                )
            );

        fanOuts.Count(fannedOut => fannedOut).Should().Be(expectedFanOuts);
    }

    [Fact]
    public async Task A_copy_after_a_long_cheer_run_is_still_known_because_each_delivery_renews_the_window()
    {
        await using EventStoreTestDbContext db = await NewContextAsync();
        DuplicateNotificationSuppressor suppressor = new(db);

        bool first = await suppressor.TryClaimAsync(
            Channel,
            "channel.cheer",
            "subscription-A",
            Cheer,
            Start,
            Window
        );
        bool second = await suppressor.TryClaimAsync(
            Channel,
            "channel.cheer",
            "subscription-A",
            Cheer,
            Start.AddMinutes(4),
            Window
        );
        // B's copies of both cheers arrive 8 minutes after the first: past its own window, inside the renewed one.
        bool copyOfFirst = await suppressor.TryClaimAsync(
            Channel,
            "channel.cheer",
            "subscription-B",
            Cheer,
            Start.AddMinutes(8),
            Window
        );
        bool copyOfSecond = await suppressor.TryClaimAsync(
            Channel,
            "channel.cheer",
            "subscription-B",
            Cheer,
            Start.AddMinutes(8),
            Window
        );

        new[] { first, second, copyOfFirst, copyOfSecond }.Should().Equal(true, true, false, false);
    }

    [Fact]
    public async Task Two_processes_claiming_one_event_at_once_fan_it_out_exactly_once()
    {
        await using (EventStoreTestDbContext schema = await NewContextAsync())
            await schema.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");

        bool[] fanOuts = await Task.WhenAll(
            ClaimOnOwnConnectionAsync("subscription-blue"),
            ClaimOnOwnConnectionAsync("subscription-green")
        );

        fanOuts.Count(fannedOut => fannedOut).Should().Be(1);
    }

    [Fact]
    public async Task Four_repeats_on_one_subscription_claimed_at_once_all_fan_out()
    {
        await using (EventStoreTestDbContext schema = await NewContextAsync())
            await schema.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");

        bool[] fanOuts = await Task.WhenAll(
            Enumerable.Range(0, 4).Select(_ => ClaimOnOwnConnectionAsync("subscription-A"))
        );

        fanOuts.Should().AllSatisfy(fannedOut => fannedOut.Should().BeTrue());
    }

    private Task<bool> ClaimOnOwnConnectionAsync(string subscriptionId) =>
        Task.Run(async () =>
        {
            await using EventStoreTestDbContext db = await NewContextAsync();
            return await new DuplicateNotificationSuppressor(db).TryClaimAsync(
                Channel,
                "channel.cheer",
                subscriptionId,
                Cheer,
                Start,
                Window
            );
        });
}
