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
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json.Linq;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Stats;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Dashboard.Stats;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Platform.Deployment;
using NomNomzBot.Infrastructure.Tests.EventStore;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Analytics;

/// <summary>
/// Proves the channel-event-log projection folds the journal's channel facts into the <see cref="ChannelEvent"/> read
/// model (event-store §3.3, schema F.4) and that reset → replay rebuilds it identically and idempotently. A spread of
/// real domain events for two viewers is appended to a relational journal, folded once, and the resulting rows are
/// asserted on their <em>shape</em> — the channel type string, the tenant attribution, the idempotency key, and the
/// scrubbed <c>Data</c> fields — not merely that rows exist. The read model is then corrupted and rebuilt from
/// position 0; the rebuilt rows must equal the original snapshot, proving the log derives from <c>EventJournal</c>
/// alone. A second incremental fold over the same head applies nothing (idempotent upsert on <c>EventId</c>).
/// </summary>
public sealed class TwitchChannelEventLogProjectionTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 22, 20, 0, 0, TimeSpan.Zero));
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000abc0e");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000abc0f");
    private static readonly DateTime Live = new(2026, 6, 22, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Folds_each_channel_fact_into_a_typed_scrubbed_row_keyed_by_event_id()
    {
        using ReadModelRebuildDatabase database = ReadModelRebuildDatabase.Open();
        await using ReadModelRebuildDbContext db = database.NewContext();
        EventJournalService journal = NewJournal(db);

        IReadOnlyList<DomainEventBase> spread = Spread();
        EventStoreSubscriber subscriber = new(journal, new EventUpcasterRegistry([]));
        foreach (DomainEventBase @event in spread)
        {
            Result<EventRecord> captured = await subscriber.CaptureAsync((dynamic)@event);
            captured.IsSuccess.Should().BeTrue(captured.ErrorMessage);
        }

        TwitchChannelEventLogProjection projection = NewProjection(db);
        ProjectionRunner runner = NewRunner(db, journal, projection);

        Result<long> applied = await runner.RunOnceAsync(projection.Name, Channel);
        applied.IsSuccess.Should().BeTrue(applied.ErrorMessage);
        applied.Value.Should().Be(spread.Count, "every appended fact is a surfaced channel event");

        List<ChannelEvent> rows = await db
            .ChannelEvents.AsNoTracking()
            .OrderBy(r => r.CreatedAt)
            .ToListAsync();

        // One row per fact, all attributed to this tenant, each keyed by its journal EventId so replay can upsert it.
        // The fold leaves UserId null (the set-based ChannelEventActorBackfill links it after the rebuild) and instead
        // snapshots the actor's Twitch id under a stable actorTwitchUserId key — including events whose actor is NOT
        // the generic "UserId" field (raid=FromUserId, gift=GifterUserId, ban=TargetUserId).
        rows.Should().HaveCount(spread.Count);
        rows.Should().OnlyContain(r => r.ChannelId == Channel);
        rows.Should().OnlyContain(r => r.UserId == null);
        rows.Select(r => r.Id).Should().BeEquivalentTo(spread.Select(e => e.EventId.ToString()));

        DataOf(rows, "channel.cheer")["actorTwitchUserId"]!.Value<string>().Should().Be("200");
        DataOf(rows, "channel.raid")["actorTwitchUserId"]!.Value<string>().Should().Be("300");
        DataOf(rows, "channel.subscription.gift")["actorTwitchUserId"]!
            .Value<string>()
            .Should()
            .Be("100");
        DataOf(rows, "channel.ban")["actorTwitchUserId"]!.Value<string>().Should().Be("400");

        rows.Select(r => r.Type)
            .Should()
            .BeEquivalentTo([
                "channel.follow",
                "channel.subscribe",
                "channel.subscription.gift",
                "channel.cheer",
                "channel.raid",
                "channel.channel_points_custom_reward_redemption.add",
                "channel.ban",
            ]);

        // The scrubbed Data carries the structured, renderable fields — and only those.
        JObject cheer = DataOf(rows, "channel.cheer");
        cheer["userId"]!.Value<string>().Should().Be("200");
        cheer["userDisplayName"]!.Value<string>().Should().Be("Bob");
        cheer["bits"]!.Value<int>().Should().Be(150);
        cheer.Should().NotContainKey("Message", "free-text is scrubbed per F.4");

        JObject raid = DataOf(rows, "channel.raid");
        raid["fromUserId"]!.Value<string>().Should().Be("300");
        raid["fromDisplayName"]!.Value<string>().Should().Be("Carol");
        raid["viewerCount"]!.Value<int>().Should().Be(42);

        JObject ban = DataOf(rows, "channel.ban");
        ban["targetUserId"]!.Value<string>().Should().Be("400");
        ban["moderatorUserId"]!.Value<string>().Should().Be("999");

        JObject gift = DataOf(rows, "channel.subscription.gift");
        gift["gifterUserId"]!.Value<string>().Should().Be("100");
        gift["giftCount"]!.Value<int>().Should().Be(2);
        gift["isAnonymous"]!.Value<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task Folds_a_received_gift_into_a_row_that_pairs_the_recipient_with_the_gifter()
    {
        using ReadModelRebuildDatabase database = ReadModelRebuildDatabase.Open();
        await using ReadModelRebuildDbContext db = database.NewContext();
        EventJournalService journal = NewJournal(db);

        IReadOnlyList<DomainEventBase> events =
        [
            new GiftSubscriptionReceivedEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live, TimeSpan.Zero),
                RecipientUserId = "200",
                RecipientDisplayName = "Bob",
                GifterUserId = "100",
                GifterDisplayName = "Alice",
                IsAnonymous = false,
                Tier = "1000",
            },
            new GiftSubscriptionReceivedEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(5), TimeSpan.Zero),
                RecipientUserId = "300",
                RecipientDisplayName = "Carol",
                GifterUserId = "",
                GifterDisplayName = "",
                IsAnonymous = true,
                Tier = "2000",
            },
        ];
        EventStoreSubscriber subscriber = new(journal, new EventUpcasterRegistry([]));
        foreach (DomainEventBase @event in events)
        {
            Result<EventRecord> captured = await subscriber.CaptureAsync((dynamic)@event);
            captured.IsSuccess.Should().BeTrue(captured.ErrorMessage);
        }

        TwitchChannelEventLogProjection projection = NewProjection(db);
        ProjectionRunner runner = NewRunner(db, journal, projection);
        Result<long> applied = await runner.RunOnceAsync(projection.Name, Channel);
        applied.Value.Should().Be(2);

        List<ChannelEvent> rows = await db
            .ChannelEvents.AsNoTracking()
            .OrderBy(r => r.CreatedAt)
            .ToListAsync();

        rows.Should().HaveCount(2);
        rows.Should().OnlyContain(r => r.Type == "channel.subscription.gift.received");
        rows.Select(r => r.Id).Should().BeEquivalentTo(events.Select(e => e.EventId.ToString()));

        JObject named = JObject.Parse(rows[0].Data!);
        named["recipientUserId"]!.Value<string>().Should().Be("200");
        named["recipientDisplayName"]!.Value<string>().Should().Be("Bob");
        named["gifterUserId"]!.Value<string>().Should().Be("100");
        named["gifterDisplayName"]!.Value<string>().Should().Be("Alice");
        named["tier"]!.Value<string>().Should().Be("1000");
        named["isAnonymous"]!.Value<bool>().Should().BeFalse();
        named["actorTwitchUserId"]!.Value<string>().Should().Be("200");

        JObject anonymous = JObject.Parse(rows[1].Data!);
        anonymous["recipientUserId"]!.Value<string>().Should().Be("300");
        anonymous["isAnonymous"]!.Value<bool>().Should().BeTrue();
        anonymous.Should().NotContainKey("gifterUserId");
        anonymous.Should().NotContainKey("gifterDisplayName");
    }

    [Fact]
    public async Task Folds_the_events_own_provider_into_data_for_platform_broken_out_reads()
    {
        using ReadModelRebuildDatabase database = ReadModelRebuildDatabase.Open();
        await using ReadModelRebuildDbContext db = database.NewContext();
        EventJournalService journal = NewJournal(db);

        IReadOnlyList<DomainEventBase> spread =
        [
            new FollowEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live, TimeSpan.Zero),
                Provider = "kick",
                UserId = "500",
                UserDisplayName = "Dana",
                UserLogin = "dana",
                FollowedAt = new(Live, TimeSpan.Zero),
            },
            new CheerEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(10), TimeSpan.Zero),
                Provider = "twitch",
                UserId = "200",
                UserDisplayName = "Bob",
                Bits = 75,
                Message = "cheer",
                IsAnonymous = false,
            },
            // A fact type with no Provider concept on the domain event (redemptions are Twitch-only
            // channel points today) — must stay untagged rather than defaulted.
            new RewardRedeemedEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(20), TimeSpan.Zero),
                RewardId = "reward-1",
                RewardTitle = "Hydrate",
                RedemptionId = "redemption-1",
                UserId = "100",
                UserDisplayName = "Alice",
                Cost = 100,
                UserInput = null,
            },
        ];
        EventStoreSubscriber subscriber = new(journal, new EventUpcasterRegistry([]));
        foreach (DomainEventBase @event in spread)
        {
            Result<EventRecord> captured = await subscriber.CaptureAsync((dynamic)@event);
            captured.IsSuccess.Should().BeTrue(captured.ErrorMessage);
        }

        TwitchChannelEventLogProjection projection = NewProjection(db);
        ProjectionRunner runner = NewRunner(db, journal, projection);
        await runner.RunOnceAsync(projection.Name, Channel);

        List<ChannelEvent> rows = await db.ChannelEvents.AsNoTracking().ToListAsync();

        DataOf(rows, "channel.follow")["provider"]!.Value<string>().Should().Be("kick");
        DataOf(rows, "channel.cheer")["provider"]!.Value<string>().Should().Be("twitch");
        DataOf(rows, "channel.channel_points_custom_reward_redemption.add")
            .Should()
            .NotContainKey(
                "provider",
                "RewardRedeemedEvent carries no Provider — must not be silently defaulted"
            );
    }

    [Fact]
    public async Task A_finished_hype_train_gives_the_stream_stats_its_level()
    {
        using ReadModelRebuildDatabase database = ReadModelRebuildDatabase.Open();
        await using ReadModelRebuildDbContext db = database.NewContext();
        EventJournalService journal = NewJournal(db);
        EventStoreSubscriber subscriber = new(journal, new EventUpcasterRegistry([]));
        HypeTrainEndedEvent ended = new()
        {
            BroadcasterId = Channel,
            OccurredAt = new(Live.AddMinutes(30), TimeSpan.Zero),
            HypeTrainId = "train-1",
            Level = 4,
            Total = 2300,
            TopContributions = [],
            EndedAt = new(Live.AddMinutes(30), TimeSpan.Zero),
        };
        Result<EventRecord> captured = await subscriber.CaptureAsync(ended);
        captured.IsSuccess.Should().BeTrue(captured.ErrorMessage);
        TwitchChannelEventLogProjection projection = NewProjection(db);
        await NewRunner(db, journal, projection).RunOnceAsync(projection.Name, Channel);
        ChannelEvent row = await db.ChannelEvents.AsNoTracking().SingleAsync();

        AuthDbContext statsDb = AuthTestBuilder.NewContext();
        statsDb.ChannelEvents.Add(row);
        await statsDb.SaveChangesAsync();
        StreamStatsDto stats = new() { Stream = new() { Id = "s-1" } };
        StreamWindow window = new(
            Channel,
            "s-1",
            new(Live),
            null,
            new(Live.AddHours(2)),
            null,
            null,
            null
        );
        HypeTrainMetric metric = new(new StreamFactReader(statsDb, new StreamBanFilter(statsDb)));
        await metric.ComputeIntoAsync(window, stats);

        stats.HypeTrain!.Level.Should().Be(4);
        DataOf([row], "channel.hype_train.end")["hype_train.level"]!
            .Value<string>()
            .Should()
            .Be("4", "the stored chat line reads this name");
    }

    [Fact]
    public async Task Reset_then_replay_rebuilds_the_log_identically_and_is_idempotent()
    {
        using ReadModelRebuildDatabase database = ReadModelRebuildDatabase.Open();
        await using ReadModelRebuildDbContext db = database.NewContext();
        EventJournalService journal = NewJournal(db);

        IReadOnlyList<DomainEventBase> spread = Spread();
        EventStoreSubscriber subscriber = new(journal, new EventUpcasterRegistry([]));
        foreach (DomainEventBase @event in spread)
        {
            Result<EventRecord> captured = await subscriber.CaptureAsync((dynamic)@event);
            captured.IsSuccess.Should().BeTrue(captured.ErrorMessage);
        }

        TwitchChannelEventLogProjection projection = NewProjection(db);
        ProjectionRunner runner = NewRunner(db, journal, projection);

        await runner.RunOnceAsync(projection.Name, Channel);
        List<string> original = await SnapshotAsync(db);
        original.Should().HaveCount(spread.Count);

        // A second incremental pass over the same head must apply nothing — the upsert is idempotent on EventId.
        Result<long> second = await runner.RunOnceAsync(projection.Name, Channel);
        second.IsSuccess.Should().BeTrue(second.ErrorMessage);
        second.Value.Should().Be(0, "the checkpoint is at the head; no new events to fold");
        (await db.ChannelEvents.CountAsync()).Should().Be(spread.Count, "no duplicate rows");

        // Corrupt every row, then rebuild from zero. Reset wipes the tenant's rows; replay re-derives them.
        foreach (ChannelEvent row in db.ChannelEvents)
        {
            row.Type = "corrupted";
            row.Data = "{}";
        }
        await db.SaveChangesAsync();

        Result<long> rebuilt = await runner.RebuildAsync(projection.Name, Channel);
        rebuilt.IsSuccess.Should().BeTrue(rebuilt.ErrorMessage);
        rebuilt.Value.Should().Be(spread.Count);

        List<string> rebuiltSnapshot = await SnapshotAsync(db);
        rebuiltSnapshot
            .Should()
            .BeEquivalentTo(
                original,
                "the channel event log must reconstruct identically from EventJournal alone"
            );
    }

    [Fact]
    public async Task Reset_is_tenant_scoped_and_never_touches_another_channels_rows()
    {
        using ReadModelRebuildDatabase database = ReadModelRebuildDatabase.Open();
        await using ReadModelRebuildDbContext db = database.NewContext();

        TwitchChannelEventLogProjection projection = NewProjection(db);

        // A foreign tenant's row that the reset must not delete.
        db.ChannelEvents.Add(
            new()
            {
                Id = Guid.NewGuid().ToString(),
                ChannelId = OtherChannel,
                Type = "channel.follow",
                Data = "{}",
                CreatedAt = Live,
                UpdatedAt = Live,
            }
        );
        // This tenant's row that the reset must delete.
        db.ChannelEvents.Add(
            new()
            {
                Id = Guid.NewGuid().ToString(),
                ChannelId = Channel,
                Type = "channel.cheer",
                Data = "{}",
                CreatedAt = Live,
                UpdatedAt = Live,
            }
        );
        await db.SaveChangesAsync();

        Result reset = await projection.ResetAsync(Channel);
        reset.IsSuccess.Should().BeTrue(reset.ErrorMessage);

        List<ChannelEvent> remaining = await db.ChannelEvents.AsNoTracking().ToListAsync();
        remaining.Should().ContainSingle().Which.ChannelId.Should().Be(OtherChannel);
    }

    // Kicks, bits and a Super Chat from before the price was kept have no price and no picture.
    [Theory]
    [InlineData("twitch", 100, null, null)]
    [InlineData("kick", 100, null, null)]
    [InlineData("youtube", 550, "$5.50", null)]
    [InlineData("youtube", 200, "$2.00", "https://example.com/sticker.png")]
    [InlineData("youtube", 550, null, null)]
    public async Task A_cheer_keeps_its_price_and_picture_and_a_rebuild_gives_the_same(
        string provider,
        int count,
        string? price,
        string? picture
    )
    {
        using ReadModelRebuildDatabase database = ReadModelRebuildDatabase.Open();
        await using ReadModelRebuildDbContext db = database.NewContext();
        EventJournalService journal = NewJournal(db);
        EventStoreSubscriber subscriber = new(journal, new EventUpcasterRegistry([]));
        CheerEvent cheer = new()
        {
            BroadcasterId = Channel,
            OccurredAt = new(Live, TimeSpan.Zero),
            Provider = provider,
            UserId = "200",
            UserDisplayName = "Bob",
            Bits = count,
            Message = "nice stream",
            IsAnonymous = false,
            AmountDisplay = price,
            ImageUrl = picture,
        };
        Result<EventRecord> captured = await subscriber.CaptureAsync(cheer);
        captured.IsSuccess.Should().BeTrue(captured.ErrorMessage);
        TwitchChannelEventLogProjection projection = NewProjection(db);
        ProjectionRunner runner = NewRunner(db, journal, projection);

        await runner.RunOnceAsync(projection.Name, Channel);

        JObject data = DataOf(await db.ChannelEvents.AsNoTracking().ToListAsync(), "channel.cheer");
        data["provider"]!.Value<string>().Should().Be(provider);
        data["bits"]!.Value<int>().Should().Be(count);
        data["amountDisplay"]?.Value<string>().Should().Be(price);
        data["imageUrl"]?.Value<string>().Should().Be(picture);
        data.ContainsKey("amountDisplay").Should().Be(price is not null);
        data.ContainsKey("imageUrl").Should().Be(picture is not null);

        List<string> original = await SnapshotAsync(db);
        Result<long> rebuilt = await runner.RebuildAsync(projection.Name, Channel);
        rebuilt.IsSuccess.Should().BeTrue(rebuilt.ErrorMessage);
        (await SnapshotAsync(db)).Should().Equal(original);
    }

    // ── helpers ──
    private static TwitchChannelEventLogProjection NewProjection(ReadModelRebuildDbContext db) =>
        new(db);

    private static EventJournalService NewJournal(ReadModelRebuildDbContext db) =>
        new(
            db,
            new TenantSequenceAllocator(db),
            new RebuildTestUnitOfWork(db),
            Clock,
            new PassthroughEventPayloadProtector(),
            Substitute.For<ICurrentUserService>()
        );

    private static ProjectionRunner NewRunner(
        ReadModelRebuildDbContext db,
        EventJournalService journal,
        IProjection projection
    ) =>
        new(
            [projection],
            journal,
            new EventUpcasterRegistry([]),
            db,
            Clock,
            new NoOpRunOnceGuard()
        );

    private static async Task<List<string>> SnapshotAsync(ReadModelRebuildDbContext db) =>
        await db
            .ChannelEvents.AsNoTracking()
            .OrderBy(r => r.Id)
            .Select(r => $"{r.Id}|{r.ChannelId}|{r.UserId}|{r.Type}|{r.Data}|{r.CreatedAt:O}")
            .ToListAsync();

    private static JObject DataOf(IEnumerable<ChannelEvent> rows, string type) =>
        JObject.Parse(rows.Single(r => r.Type == type).Data!);

    private static IReadOnlyList<DomainEventBase> Spread() =>
        [
            new FollowEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live, TimeSpan.Zero),
                UserId = "100",
                UserDisplayName = "Alice",
                UserLogin = "alice",
                FollowedAt = new(Live, TimeSpan.Zero),
            },
            new NewSubscriptionEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(10), TimeSpan.Zero),
                UserId = "200",
                UserDisplayName = "Bob",
                Tier = "1000",
            },
            new GiftSubscriptionEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(20), TimeSpan.Zero),
                GifterUserId = "100",
                GifterDisplayName = "Alice",
                Tier = "1000",
                GiftCount = 2,
                IsAnonymous = false,
                Recipients = [],
            },
            new CheerEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(30), TimeSpan.Zero),
                UserId = "200",
                UserDisplayName = "Bob",
                Bits = 150,
                Message = "Cheer150 nice stream",
                IsAnonymous = false,
            },
            new RaidEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(40), TimeSpan.Zero),
                FromUserId = "300",
                FromDisplayName = "Carol",
                FromLogin = "carol",
                ViewerCount = 42,
            },
            new RewardRedeemedEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(50), TimeSpan.Zero),
                RewardId = "reward-1",
                RewardTitle = "Hydrate",
                RedemptionId = "redemption-1",
                UserId = "100",
                UserDisplayName = "Alice",
                Cost = 100,
                UserInput = null,
            },
            new UserBannedEvent
            {
                BroadcasterId = Channel,
                OccurredAt = new(Live.AddSeconds(60), TimeSpan.Zero),
                TargetUserId = "400",
                TargetDisplayName = "Mallory",
                ModeratorUserId = "999",
                Reason = "spam",
            },
        ];
}
