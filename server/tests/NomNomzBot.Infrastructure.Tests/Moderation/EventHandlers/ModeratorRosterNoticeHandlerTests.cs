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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Infrastructure.DevPlatform;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation.EventHandlers;
using NomNomzBot.Infrastructure.Notifications.Sources;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.EventHandlers;

/// <summary>
/// S-MOD-OWNER-WATCH: the Twitch sample payloads for channel.moderator.add and channel.moderator.remove go through
/// the real translators and the real handler; the owner finds one unread notice per change in the inbox.
/// </summary>
public sealed class ModeratorRosterNoticeHandlerTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero));
    private static readonly Guid Channel = Guid.CreateVersion7();

    private static EventSubNotification Notification(string type, string payload)
    {
        using JsonDocument doc = JsonDocument.Parse(payload);
        return new()
        {
            MessageId = "msg-1",
            MessageTimestamp = Clock.GetUtcNow(),
            SubscriptionType = type,
            SubscriptionVersion = "1",
            SubscriptionId = "test-subscription",
            BroadcasterId = Channel,
            TwitchBroadcasterUserId = "broadcaster-99",
            Event = doc.RootElement.Clone(),
        };
    }

    [Fact]
    public async Task A_moderator_added_event_writes_a_notice_that_names_the_moderator()
    {
        CapturingEventBus bus = new();
        await new ChannelModeratorAddTranslator(bus, Clock).TranslateAsync(
            Notification(
                "channel.moderator.add",
                EventSamplePayloads.ByWireName["moderation.moderator.added"]
            )
        );
        ModeratorAddedEvent added = bus.EventsOf<ModeratorAddedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        SecurityNoticeTestDbContext db = SecurityNoticeTestDbContext.New();

        await new ModeratorRosterNoticeHandler(
            new SecurityNoticeService(db, Clock, Substitute.For<IActionRequiredChangeNotifier>())
        ).HandleAsync(added);

        SecurityNotice notice = (await db.SecurityNotices.ToListAsync())
            .Should()
            .ContainSingle()
            .Subject;
        notice.BroadcasterId.Should().Be(Channel);
        notice.NoticeType.Should().Be("moderator_added");
        notice.Reason.Should().Be("TwitchDev");
        notice.AcknowledgedAt.Should().BeNull();
        List<ActionRequiredItemDto> items = (
            await new SecurityNoticeSource(db).GetItemsAsync(Channel, new HashSet<string>())
        ).Value;
        ActionRequiredItemDto item = items.Should().ContainSingle().Subject;
        item.Kind.Should().Be("moderator_added");
        item.Severity.Should().Be("warning");
        item.TitleKey.Should().Be("attention_security_moderator_added_title");
        item.Parameters["reason"].Should().Be("TwitchDev");
    }

    [Fact]
    public async Task A_moderator_removed_event_writes_an_info_notice()
    {
        CapturingEventBus bus = new();
        await new ChannelModeratorRemoveTranslator(bus, Clock).TranslateAsync(
            Notification(
                "channel.moderator.remove",
                EventSamplePayloads.ByWireName["moderation.moderator.removed"]
            )
        );
        ModeratorRemovedEvent removed = bus.EventsOf<ModeratorRemovedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        SecurityNoticeTestDbContext db = SecurityNoticeTestDbContext.New();

        await new ModeratorRosterNoticeHandler(
            new SecurityNoticeService(db, Clock, Substitute.For<IActionRequiredChangeNotifier>())
        ).HandleAsync(removed);

        List<ActionRequiredItemDto> items = (
            await new SecurityNoticeSource(db).GetItemsAsync(Channel, new HashSet<string>())
        ).Value;
        ActionRequiredItemDto item = items.Should().ContainSingle().Subject;
        item.Kind.Should().Be("moderator_removed");
        item.Severity.Should().Be("info");
        item.MessageKey.Should().Be("attention_security_moderator_removed_message");
    }
}
