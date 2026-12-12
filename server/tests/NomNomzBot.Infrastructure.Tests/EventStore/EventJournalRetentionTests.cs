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

using System.Reflection;
using FluentAssertions;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Infrastructure.EventStore;

namespace NomNomzBot.Infrastructure.Tests.EventStore;

/// <summary>
/// Proves the journal retention rule: it deletes only old rows of the operational event types, it never
/// touches fresh rows or any other type, and no projection reads a type it deletes (so a replay and every
/// read model give the same result after a trim).
/// </summary>
public sealed class EventJournalRetentionTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Cutoff = Now.AddDays(-30);

    [Fact]
    public async Task TrimAsync_deletes_only_old_rows_of_the_trimmable_types()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Guid tenant = Guid.NewGuid();

        await using (EventStoreTestDbContext seed = database.NewContext())
        {
            long position = 0;
            foreach ((string type, int ageDays) in Rows())
                seed.EventJournals.Add(Row(tenant, ++position, type, Now.AddDays(-ageDays)));
            await seed.SaveChangesAsync();
        }

        int deleted;
        await using (EventStoreTestDbContext db = database.NewContext())
            deleted = await EventJournalRetention.TrimAsync(db, Cutoff, CancellationToken.None);

        await using EventStoreTestDbContext reader = database.NewContext();
        List<string> kept = reader
            .EventJournals.OrderBy(row => row.Id)
            .Select(row => row.EventType + "@" + (int)(Now - row.RecordedAt).TotalDays)
            .ToList();

        deleted.Should().Be(2, "only the two old rows of a trimmable type are past the rule");
        kept.Should()
            .Equal(
                "SongChangedEvent@5",
                "ChatMessageReceivedEvent@400",
                "CurrencyCreditedEvent@400",
                "RefreshTokenReuseDetectedEvent@400"
            );
    }

    [Fact]
    public async Task TrimAsync_deletes_more_rows_than_one_batch()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        Guid tenant = Guid.NewGuid();

        await using (EventStoreTestDbContext seed = database.NewContext())
        {
            for (int i = 1; i <= 5_200; i++)
                seed.EventJournals.Add(Row(tenant, i, "ObsEventReceivedEvent", Now.AddDays(-90)));
            await seed.SaveChangesAsync();
        }

        int deleted;
        await using (EventStoreTestDbContext db = database.NewContext())
            deleted = await EventJournalRetention.TrimAsync(db, Cutoff, CancellationToken.None);

        await using EventStoreTestDbContext reader = database.NewContext();
        deleted.Should().Be(5_200);
        reader.EventJournals.Should().BeEmpty();
    }

    [Fact]
    public void No_projection_reads_a_type_the_rule_deletes()
    {
        List<(string Projection, IReadOnlySet<string> Types)> subscribed =
            typeof(EventJournalRetention)
                .Assembly.GetTypes()
                .Where(type =>
                    type is { IsClass: true, IsAbstract: false }
                    && typeof(IProjection).IsAssignableFrom(type)
                )
                .Select(type => (type.Name, SubscribedSetOf(type)))
                .ToList();

        subscribed
            .Should()
            .NotBeEmpty("the check must see the real projections or it proves nothing");

        List<string> clashes =
        [
            .. subscribed.SelectMany(entry =>
                entry
                    .Types.Intersect(EventJournalRetention.TrimmableEventTypes)
                    .Select(type => $"{entry.Projection} reads {type}")
            ),
        ];
        clashes
            .Should()
            .BeEmpty("a projection that reads a deleted type would lose input on replay");
    }

    // The import replay projection is a documented no-op (it applies nothing), so it reads no row.
    private static IReadOnlySet<string> SubscribedSetOf(Type projection)
    {
        if (projection == typeof(ImportReplayProjection))
            return new HashSet<string>();

        FieldInfo? field = projection.GetField(
            "Subscribed",
            BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public
        );
        field
            .Should()
            .NotBeNull(
                $"{projection.Name} must declare a static Subscribed set this check can read"
            );
        return (HashSet<string>)field!.GetValue(null)!;
    }

    private static IEnumerable<(string Type, int AgeDays)> Rows() =>
        [
            ("EventSubNotificationJournaledEvent", 60),
            ("TtsUtteranceDispatchedEvent", 31),
            ("SongChangedEvent", 5),
            ("ChatMessageReceivedEvent", 400),
            ("CurrencyCreditedEvent", 400),
            ("RefreshTokenReuseDetectedEvent", 400),
        ];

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
}
