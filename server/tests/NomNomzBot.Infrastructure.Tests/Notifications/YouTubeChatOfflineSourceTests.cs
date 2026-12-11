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
/// A bot line to YouTube while the streamer is offline is not sent. The streamer must see that in the inbox
/// once per offline period, and the item must clear when they go live on YouTube.
/// </summary>
public sealed class YouTubeChatOfflineSourceTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192b000-0000-7000-8000-0000000000f1");
    private static readonly Guid OtherChannelId = Guid.Parse(
        "0192b000-0000-7000-8000-0000000000f2"
    );
    private static readonly Guid YouTubeTenant = Guid.Parse("0192b000-0000-7000-8000-0000000000f3");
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

    private static EventJournal Dropped(Guid channelId, long position, DateTime occurredAt) =>
        Row(
            channelId,
            position,
            occurredAt,
            new YouTubeChatSendOfflineEvent
            {
                BroadcasterId = channelId,
                YouTubeChannelId = YouTubeTenant,
                OccurredAt = new DateTimeOffset(occurredAt),
            }
        );

    private static EventJournal Resumed(Guid channelId, long position, DateTime occurredAt) =>
        Row(
            channelId,
            position,
            occurredAt,
            new YouTubeChatSendResumedEvent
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
            await new YouTubeChatOfflineSource(
                db,
                new FakeTimeProvider(new DateTimeOffset(T0 + sinceT0))
            ).GetItemsAsync(ChannelId, new HashSet<string>())
        ).Value;

    [Fact]
    public async Task A_dropped_offline_line_is_one_info_item_on_its_own_channel()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            Dropped(ChannelId, 1, T0),
            Dropped(OtherChannelId, 1, T0)
        );

        ActionRequiredItemDto item = (await ItemsAsync(db, TimeSpan.FromHours(1)))
            .Should()
            .ContainSingle()
            .Subject;

        item.Id.Should().Be($"youtube-chat-offline:{ChannelId}:{T0.Ticks}");
        item.Kind.Should().Be("youtube_chat_offline");
        item.Severity.Should().Be("info");
        item.TitleKey.Should().Be("attention_youtube_chat_offline_title");
        item.MessageKey.Should().Be("attention_youtube_chat_offline_message");
        item.DetectedAt.Should().Be(T0);
    }

    [Fact]
    public async Task Going_live_on_YouTube_clears_the_item()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            Dropped(ChannelId, 1, T0),
            Resumed(ChannelId, 2, T0.AddHours(3))
        );

        (await ItemsAsync(db, TimeSpan.FromHours(4))).Should().BeEmpty();
    }

    [Fact]
    public async Task A_drop_after_the_next_stream_is_a_new_item()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            Dropped(ChannelId, 1, T0),
            Resumed(ChannelId, 2, T0.AddHours(3)),
            Dropped(ChannelId, 3, T0.AddHours(5))
        );

        (await ItemsAsync(db, TimeSpan.FromHours(6)))
            .Should()
            .ContainSingle()
            .Which.Id.Should()
            .Be($"youtube-chat-offline:{ChannelId}:{T0.AddHours(5).Ticks}");
    }

    [Fact]
    public async Task A_drop_older_than_a_day_is_gone()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            Dropped(ChannelId, 1, T0)
        );

        (await ItemsAsync(db, TimeSpan.FromHours(25))).Should().BeEmpty();
    }

    [Fact]
    public void The_drop_and_the_go_live_refresh_the_inbox_live()
    {
        YouTubeChatOfflineSource source = new(
            ActionRequiredInboxServiceTestDbContext.New(),
            new FakeTimeProvider(new DateTimeOffset(T0))
        );

        source
            .InvalidatingEventTypes.Should()
            .BeEquivalentTo(["YouTubeChatSendOfflineEvent", "YouTubeChatSendResumedEvent"]);
    }
}
