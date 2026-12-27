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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Billing.Events;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Billing;

/// <summary>
/// Proves cost-driver metering + quota enforcement (monetization-billing.md §3.3): a record accumulates into the
/// current-period counter and fires <c>UsageQuotaExceededEvent</c> once on crossing; a check reports remaining
/// without incrementing; an unlimited channel is counted but never refused; and a non-positive quantity is rejected. Runs on a real
/// relational SQLite <c>EventStoreTestDbContext</c> (not EF InMemory, which does not support
/// <c>ExecuteUpdateAsync</c> — the S004/S004b atomic-write mechanism <c>RecordAsync</c> now uses, S004c). Tier
/// resolution is stubbed via <see cref="TestTiers"/> rather than the real <c>BillingTierService</c>, so this
/// exercises exactly the metering/quota contract, independent of the tier catalogue's own persistence.
/// </summary>
public sealed class UsageMeteringServiceTests : IDisposable
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000e5");
    private static readonly DateTimeOffset Now = new(2026, 6, 22, 12, 0, 0, TimeSpan.Zero);
    private const string Metric = "api_calls";

    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"nomnomz_usage_metering_{Guid.NewGuid():N}.db"
    );

    private string ConnectionString => $"Data Source={_dbPath}";

    public void Dispose()
    {
        // S119b: scope the pool flush to THIS test's own connection string — ClearAllPools() releases
        // pooled native handles process-wide, including ones other test classes running in parallel are
        // actively using (the S119 host-crash root cause).
        using (SqliteConnection ownPool = new(ConnectionString))
            SqliteConnection.ClearPool(ownPool);

        if (File.Exists(_dbPath))
            File.Delete(_dbPath);
    }

    private async Task<EventStoreTestDbContext> NewContextAsync()
    {
        DbContextOptions<EventStoreTestDbContext> options =
            new DbContextOptionsBuilder<EventStoreTestDbContext>()
                .UseSqlite($"Data Source={_dbPath}")
                .Options;
        EventStoreTestDbContext db = new(options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private static UsageMeteringService NewService(
        EventStoreTestDbContext db,
        IBillingTierService tiers,
        RecordingEventBus bus,
        IConfiguration? configuration = null
    ) => new(db, tiers, bus, new FakeTimeProvider(Now), configuration ?? TestConfiguration.Empty());

    [Fact]
    public async Task Record_accumulates_and_fires_the_quota_event_once_on_crossing()
    {
        EventStoreTestDbContext db = await NewContextAsync();
        RecordingEventBus bus = new();
        UsageMeteringService sut = NewService(db, TestTiers.WithLimit(Metric, 100), bus);

        (await sut.RecordAsync(Channel, Metric, 60)).IsSuccess.Should().BeTrue();
        bus.Published.OfType<UsageQuotaExceededEvent>().Should().BeEmpty(); // 60 < 100

        await sut.RecordAsync(Channel, Metric, 50); // 110 >= 100 — crosses
        bus.Published.OfType<UsageQuotaExceededEvent>()
            .Should()
            .ContainSingle(e => e.Used == 110 && e.Limit == 100);
        (await db.UsageRecords.AsNoTracking().SingleAsync(u => u.MetricKey == Metric))
            .Quantity.Should()
            .Be(110);
    }

    [Fact]
    public async Task Check_reports_remaining_without_incrementing()
    {
        EventStoreTestDbContext db = await NewContextAsync();
        UsageMeteringService sut = NewService(db, TestTiers.WithLimit(Metric, 100), new());
        await sut.RecordAsync(Channel, Metric, 30);

        QuotaCheckDto within = (await sut.CheckAsync(Channel, Metric, 10)).Value;
        within.Used.Should().Be(30);
        within.Limit.Should().Be(100);
        within.Remaining.Should().Be(70);
        within.Allowed.Should().BeTrue();

        (await sut.CheckAsync(Channel, Metric, 100)).Value.Allowed.Should().BeFalse(); // 30 + 100 > 100
        (await db.UsageRecords.AsNoTracking().SingleAsync(u => u.MetricKey == Metric))
            .Quantity.Should()
            .Be(30); // unchanged
    }

    [Fact]
    public async Task Record_counts_an_unlimited_channel_and_never_reports_a_crossed_quota()
    {
        EventStoreTestDbContext db = await NewContextAsync();
        RecordingEventBus bus = new();
        UsageMeteringService sut = NewService(db, TestTiers.Unlimited(), bus);

        await sut.RecordAsync(Channel, Metric, 999);
        await sut.RecordAsync(Channel, Metric, 1);

        QuotaCheckDto check = (await sut.CheckAsync(Channel, Metric, 10)).Value;
        check.Used.Should().Be(1_000);
        check.Limit.Should().Be(-1);
        check.Allowed.Should().BeTrue();
        bus.Published.OfType<UsageQuotaExceededEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Record_rejects_a_non_positive_quantity()
    {
        EventStoreTestDbContext db = await NewContextAsync();
        UsageMeteringService sut = NewService(db, TestTiers.WithLimit(Metric, 100), new());

        (await sut.RecordAsync(Channel, Metric, 0)).ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    private static async Task<Guid> SeedChannelAsync(
        EventStoreTestDbContext db,
        bool ownerIsPlatform,
        int createdDay = 1,
        string? twitchUserId = null
    )
    {
        string name = $"user{createdDay}{twitchUserId}";
        NomNomzBot.Domain.Identity.Entities.User owner = new()
        {
            Username = name,
            UsernameNormalized = name,
            DisplayName = name,
            TwitchUserId = twitchUserId,
            IsPlatformPrincipal = ownerIsPlatform,
            CreatedAt = new DateTime(2026, 1, createdDay, 0, 0, 0, DateTimeKind.Utc),
        };
        NomNomzBot.Domain.Identity.Entities.Channel channel = new()
        {
            OwnerUserId = owner.Id,
            Name = name,
            NameNormalized = name,
        };
        db.Users.Add(owner);
        db.Channels.Add(channel);
        await db.SaveChangesAsync();
        return channel.Id;
    }

    [Fact]
    public async Task Check_never_caps_the_earliest_platform_principals_channel()
    {
        EventStoreTestDbContext db = await NewContextAsync();
        Guid ownerChannel = await SeedChannelAsync(db, ownerIsPlatform: true, createdDay: 1);
        UsageMeteringService sut = NewService(db, TestTiers.WithLimit(Metric, 100), new());
        await sut.RecordAsync(ownerChannel, Metric, 5_000); // far over the free limit

        QuotaCheckDto check = (await sut.CheckAsync(ownerChannel, Metric, 10)).Value;

        check.Allowed.Should().BeTrue();
        check.Limit.Should().Be(-1);
        check.Remaining.Should().Be(long.MaxValue);
        check.Used.Should().Be(5_000);
    }

    [Fact]
    public async Task Check_still_caps_a_later_platform_principals_channel()
    {
        EventStoreTestDbContext db = await NewContextAsync();
        await SeedChannelAsync(db, ownerIsPlatform: true, createdDay: 1);
        Guid laterChannel = await SeedChannelAsync(db, ownerIsPlatform: true, createdDay: 2);
        UsageMeteringService sut = NewService(db, TestTiers.WithLimit(Metric, 100), new());
        await sut.RecordAsync(laterChannel, Metric, 5_000);

        QuotaCheckDto check = (await sut.CheckAsync(laterChannel, Metric, 10)).Value;

        check.Allowed.Should().BeFalse();
        check.Limit.Should().Be(100);
        check.Remaining.Should().Be(0);
    }

    [Fact]
    public async Task Check_prefers_the_configured_initial_admin_over_the_earliest_principal()
    {
        EventStoreTestDbContext db = await NewContextAsync();
        Guid earliestChannel = await SeedChannelAsync(db, ownerIsPlatform: true, createdDay: 1);
        Guid configuredChannel = await SeedChannelAsync(
            db,
            ownerIsPlatform: true,
            createdDay: 2,
            twitchUserId: "777"
        );
        UsageMeteringService sut = NewService(
            db,
            TestTiers.WithLimit(Metric, 100),
            new(),
            TestConfiguration.With("App:InitialAdminTwitchId", "777")
        );
        await sut.RecordAsync(configuredChannel, Metric, 5_000);
        await sut.RecordAsync(earliestChannel, Metric, 5_000);

        QuotaCheckDto configured = (await sut.CheckAsync(configuredChannel, Metric, 10)).Value;
        QuotaCheckDto earliest = (await sut.CheckAsync(earliestChannel, Metric, 10)).Value;

        configured.Allowed.Should().BeTrue();
        configured.Limit.Should().Be(-1);
        earliest.Allowed.Should().BeFalse();
        earliest.Limit.Should().Be(100);
    }

    [Fact]
    public async Task Check_still_refuses_an_ordinary_channel_over_its_limit()
    {
        EventStoreTestDbContext db = await NewContextAsync();
        Guid channelId = await SeedChannelAsync(db, ownerIsPlatform: false);
        UsageMeteringService sut = NewService(db, TestTiers.WithLimit(Metric, 100), new());
        await sut.RecordAsync(channelId, Metric, 5_000);

        QuotaCheckDto check = (await sut.CheckAsync(channelId, Metric, 10)).Value;

        check.Allowed.Should().BeFalse();
        check.Limit.Should().Be(100);
        check.Remaining.Should().Be(0);
    }
}
