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
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.EventStore.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Notifications.Sources;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// When the bot uses up the YouTube API quota, YouTube chat, commands and events stop until Google resets it.
/// The streamer must see that in the inbox, once per outage, and the item must clear when reads work again.
/// </summary>
public sealed class YouTubeQuotaExhaustedSourceTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192b000-0000-7000-8000-0000000000e1");
    private static readonly Guid OtherChannelId = Guid.Parse(
        "0192b000-0000-7000-8000-0000000000e2"
    );
    private static readonly DateTime T0 = new(2026, 12, 10, 18, 0, 0, DateTimeKind.Utc);

    private static EventJournal Row(
        Guid channelId,
        long position,
        DateTime occurredAt,
        DomainEventBase domainEvent
    ) =>
        new()
        {
            EventId = Guid.NewGuid(),
            BroadcasterId = channelId,
            StreamPosition = position,
            EventType = domainEvent.GetType().Name,
            EventVersion = 1,
            Source = "domain",
            Payload = JsonConvert.SerializeObject(domainEvent),
            Metadata = "{}",
            OccurredAt = occurredAt,
            RecordedAt = occurredAt,
        };

    private static EventJournal Exhausted(Guid channelId, long position, DateTime occurredAt) =>
        Row(
            channelId,
            position,
            occurredAt,
            new YouTubeQuotaExhaustedEvent
            {
                BroadcasterId = channelId,
                OccurredAt = new DateTimeOffset(occurredAt),
            }
        );

    private static EventJournal Restored(Guid channelId, long position, DateTime occurredAt) =>
        Row(
            channelId,
            position,
            occurredAt,
            new YouTubeQuotaRestoredEvent
            {
                BroadcasterId = channelId,
                OccurredAt = new DateTimeOffset(occurredAt),
            }
        );

    private static async Task<ActionRequiredInboxServiceTestDbContext> SeedAsync(
        params EventJournal[] rows
    )
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.EventJournals.AddRange(rows);
        await db.SaveChangesAsync();
        return db;
    }

    private static async Task<List<ActionRequiredItemDto>> ItemsAsync(
        ActionRequiredInboxServiceTestDbContext db,
        TimeSpan sinceT0
    ) =>
        (
            await new YouTubeQuotaExhaustedSource(
                db,
                new FakeTimeProvider(new DateTimeOffset(T0 + sinceT0))
            ).GetItemsAsync(ChannelId, new HashSet<string>())
        ).Value;

    [Fact]
    public async Task A_used_up_quota_is_one_warning_that_points_to_integrations()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            Exhausted(ChannelId, 1, T0),
            Exhausted(ChannelId, 2, T0.AddHours(1)),
            Exhausted(OtherChannelId, 1, T0)
        );

        ActionRequiredItemDto item = (await ItemsAsync(db, TimeSpan.FromHours(2)))
            .Should()
            .ContainSingle()
            .Subject;

        item.Id.Should().Be($"youtube-quota:{ChannelId}:{T0.Ticks}");
        item.Kind.Should().Be("youtube_quota_exhausted");
        item.Severity.Should().Be("warning");
        item.TitleKey.Should().Be("attention_youtube_quota_exhausted_title");
        item.MessageKey.Should().Be("attention_youtube_quota_exhausted_message");
        item.DeepLinkRoute.Should().Be("integrations");
        item.DetectedAt.Should().Be(T0.AddHours(1));
    }

    [Fact]
    public async Task Reads_that_work_again_clear_the_item()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            Exhausted(ChannelId, 1, T0),
            Restored(ChannelId, 2, T0.AddHours(3))
        );

        (await ItemsAsync(db, TimeSpan.FromHours(4))).Should().BeEmpty();
    }

    [Fact]
    public async Task A_new_outage_after_a_restore_is_a_new_item()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            Exhausted(ChannelId, 1, T0),
            Restored(ChannelId, 2, T0.AddHours(3)),
            Exhausted(ChannelId, 3, T0.AddHours(5))
        );

        (await ItemsAsync(db, TimeSpan.FromHours(6)))
            .Should()
            .ContainSingle()
            .Which.Id.Should()
            .Be($"youtube-quota:{ChannelId}:{T0.AddHours(5).Ticks}");
    }

    [Fact]
    public async Task An_outage_older_than_a_day_is_gone()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            Exhausted(ChannelId, 1, T0)
        );

        (await ItemsAsync(db, TimeSpan.FromHours(25))).Should().BeEmpty();
    }

    [Fact]
    public void The_outage_and_the_restore_refresh_the_inbox_live()
    {
        YouTubeQuotaExhaustedSource source = new(
            ActionRequiredInboxServiceTestDbContext.New(),
            new FakeTimeProvider(new DateTimeOffset(T0))
        );

        source
            .InvalidatingEventTypes.Should()
            .BeEquivalentTo(["YouTubeQuotaExhaustedEvent", "YouTubeQuotaRestoredEvent"]);
    }
}
