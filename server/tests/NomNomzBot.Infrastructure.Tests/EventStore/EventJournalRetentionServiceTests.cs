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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Infrastructure.EventStore;

namespace NomNomzBot.Infrastructure.Tests.EventStore;

/// <summary>
/// Proves the retention worker's pass: it trims rows older than the configured number of days, a setting of
/// zero turns the trim off, and a pass is skipped when another instance holds the run-once lease.
/// </summary>
public sealed class EventJournalRetentionServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task TrimOnceAsync_deletes_trimmable_rows_older_than_the_default_thirty_days()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        await Seed(database);

        int deleted = await Service(database, retentionDays: null, new GrantingGuard())
            .TrimOnceAsync(CancellationToken.None);

        deleted.Should().Be(1);
        (await Remaining(database))
            .Should()
            .Equal("SongChangedEvent@5", "ChatMessageReceivedEvent@90");
    }

    [Fact]
    public async Task TrimOnceAsync_honors_the_configured_retention_days()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        await Seed(database);

        int deleted = await Service(database, retentionDays: "3", new GrantingGuard())
            .TrimOnceAsync(CancellationToken.None);

        deleted.Should().Be(2);
        (await Remaining(database)).Should().Equal("ChatMessageReceivedEvent@90");
    }

    [Fact]
    public async Task TrimOnceAsync_with_zero_days_keeps_every_row()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        await Seed(database);

        int deleted = await Service(database, retentionDays: "0", new GrantingGuard())
            .TrimOnceAsync(CancellationToken.None);

        deleted.Should().Be(0);
        (await Remaining(database)).Should().HaveCount(3);
    }

    [Fact]
    public async Task TrimOnceAsync_deletes_nothing_when_the_lease_is_held_elsewhere()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        await Seed(database);

        int deleted = await Service(database, retentionDays: null, new DenyingGuard())
            .TrimOnceAsync(CancellationToken.None);

        deleted.Should().Be(0);
        (await Remaining(database)).Should().HaveCount(3);
    }

    private static EventJournalRetentionService Service(
        SqliteTestDatabase database,
        string? retentionDays,
        IRunOnceGuard guard
    )
    {
        Dictionary<string, string?> settings = new();
        if (retentionDays is not null)
            settings["EventStore:RetentionDays"] = retentionDays;
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings)
            .Build();

        ServiceProvider provider = new ServiceCollection()
            .AddScoped<IApplicationDbContext>(_ => database.NewContext())
            .BuildServiceProvider();

        return new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            guard,
            configuration,
            new FakeTimeProvider(Now),
            NullLogger<EventJournalRetentionService>.Instance
        );
    }

    // One old trimmable row (10 days), one fresh trimmable row (5 days), one old protected row (90 days).
    private static async Task Seed(SqliteTestDatabase database)
    {
        Guid tenant = Guid.NewGuid();
        await using EventStoreTestDbContext seed = database.NewContext();
        seed.EventJournals.Add(Row(tenant, 1, "SongChangedEvent", Now.UtcDateTime.AddDays(-35)));
        seed.EventJournals.Add(Row(tenant, 2, "SongChangedEvent", Now.UtcDateTime.AddDays(-5)));
        seed.EventJournals.Add(
            Row(tenant, 3, "ChatMessageReceivedEvent", Now.UtcDateTime.AddDays(-90))
        );
        await seed.SaveChangesAsync();
    }

    private static async Task<List<string>> Remaining(SqliteTestDatabase database)
    {
        await using EventStoreTestDbContext reader = database.NewContext();
        return reader
            .EventJournals.OrderBy(row => row.Id)
            .AsEnumerable()
            .Select(row => row.EventType + "@" + (int)(Now.UtcDateTime - row.RecordedAt).TotalDays)
            .ToList();
    }

    private static EventJournal Row(Guid tenant, long position, string type, DateTime recordedAt) =>
        new()
        {
            EventId = Guid.NewGuid(),
            BroadcasterId = tenant,
            StreamPosition = position,
            EventType = type,
            EventVersion = 1,
            Source = "domain",
            Payload = "{}",
            Metadata = "{}",
            OccurredAt = recordedAt,
            RecordedAt = recordedAt,
        };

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

    private sealed class DenyingGuard : IRunOnceGuard
    {
        public Task<IAsyncDisposable?> TryAcquireAsync(
            string resourceName,
            TimeSpan ttl,
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IAsyncDisposable?>(null);
    }
}
