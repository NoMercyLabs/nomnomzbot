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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing.Translators;

/// <summary>
/// Behaviour tests for the <c>channel.moderate</c> (v2) mega-event translator. Each proves the general mapping:
/// the <c>action</c> string becomes <see cref="ModerationActionTakenEvent.ActionType"/>, the moderator is always
/// captured, the raw broadcaster id becomes <see cref="ModerationActionTakenEvent.ChannelId"/>, and when the
/// action's same-named nested object names a target chatter that target (and any reason) is lifted onto the
/// event. Covered action variants: a <c>ban</c> (target + reason), a <c>delete</c> (target, no reason), and a
/// settings action (<c>emoteonly</c>, no target).
/// </summary>
public sealed class ChannelModerateTranslatorTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));

    private static EventSubNotification Notification(Guid tenant, string payload)
    {
        using JsonDocument doc = JsonDocument.Parse(payload);
        return new()
        {
            MessageId = "msg-moderate-1",
            MessageTimestamp = new(2026, 6, 20, 11, 30, 0, TimeSpan.Zero),
            SubscriptionType = "channel.moderate",
            SubscriptionVersion = "2",
            SubscriptionId = "test-subscription",
            BroadcasterId = tenant,
            TwitchBroadcasterUserId = "423374343",
            Event = doc.RootElement.Clone(),
        };
    }

    [Fact]
    public async Task ChannelModerate_BanAction_MapsActionModeratorAndTargetWithReason()
    {
        Guid tenant = Guid.NewGuid();
        CapturingEventBus bus = new();
        ChannelModerateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                tenant,
                """
                {
                    "broadcaster_user_id": "423374343",
                    "moderator_user_id": "424596340",
                    "moderator_user_login": "quotrok",
                    "moderator_user_name": "quotrok",
                    "action": "ban",
                    "followers": null,
                    "ban": {
                        "user_id": "141981764",
                        "user_login": "twitchdev",
                        "user_name": "TwitchDev",
                        "reason": "rule violation"
                    },
                    "timeout": null,
                    "delete": null
                }
                """
            )
        );

        ModerationActionTakenEvent published = bus.EventsOf<ModerationActionTakenEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.BroadcasterId.Should().Be(tenant);
        published.ChannelId.Should().Be("423374343", "the raw broadcaster id is carried through");
        published.ActionType.Should().Be("ban");
        published.ModeratorId.Should().Be("424596340");
        published
            .TargetUserId.Should()
            .Be("141981764", "the ban action's nested object names the target chatter");
        published.Reason.Should().Be("rule violation");
        published.OccurredAt.Should().Be(Clock.GetUtcNow());
    }

    [Fact]
    public async Task ChannelModerate_DeleteAction_MapsTargetWithoutReason()
    {
        Guid tenant = Guid.NewGuid();
        CapturingEventBus bus = new();
        ChannelModerateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                tenant,
                """
                {
                    "broadcaster_user_id": "423374343",
                    "moderator_user_id": "424596340",
                    "action": "delete",
                    "ban": null,
                    "delete": {
                        "user_id": "141981764",
                        "user_login": "twitchdev",
                        "user_name": "TwitchDev",
                        "message_id": "abc-123",
                        "message_body": "bad message"
                    }
                }
                """
            )
        );

        ModerationActionTakenEvent published = bus.EventsOf<ModerationActionTakenEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.ActionType.Should().Be("delete");
        published.ModeratorId.Should().Be("424596340");
        published
            .TargetUserId.Should()
            .Be("141981764", "the delete action's nested object names the target chatter");
        published.Reason.Should().BeNull("the delete object carries no reason field");
        published.OccurredAt.Should().Be(Clock.GetUtcNow());
    }

    [Fact]
    public async Task ChannelModerate_DeleteAction_NamesTheModeratorAndMessageWithoutASecondDeletionEvent()
    {
        Guid tenant = Guid.NewGuid();
        CapturingEventBus bus = new();
        ChannelModerateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                tenant,
                """
                {
                    "broadcaster_user_id": "423374343",
                    "moderator_user_id": "424596340",
                    "moderator_user_login": "ana",
                    "moderator_user_name": "Ana",
                    "action": "delete",
                    "delete": {
                        "user_id": "141981764",
                        "user_login": "twitchdev",
                        "user_name": "TwitchDev",
                        "message_id": "abc-123",
                        "message_body": "bad message"
                    }
                }
                """
            )
        );

        // One deletion must stay ONE ChatMessageDeletedEvent (that topic already feeds the store, overlays,
        // journal, webhooks); this feed only enriches the moderation event with who and which message.
        bus.EventsOf<ChatMessageDeletedEvent>().Should().BeEmpty();
        ModerationActionTakenEvent moderated = bus.EventsOf<ModerationActionTakenEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        moderated.ActionType.Should().Be("delete");
        moderated.MessageId.Should().Be("abc-123");
        moderated.TargetUserId.Should().Be("141981764");
        moderated.ModeratorId.Should().Be("424596340");
        moderated.ModeratorDisplayName.Should().Be("Ana");
    }

    [Fact]
    public async Task ChannelModerate_SettingsAction_HasNoTargetUser()
    {
        Guid tenant = Guid.NewGuid();
        CapturingEventBus bus = new();
        ChannelModerateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                tenant,
                """
                {
                    "broadcaster_user_id": "423374343",
                    "moderator_user_id": "424596340",
                    "action": "emoteonly",
                    "ban": null,
                    "delete": null,
                    "followers": null
                }
                """
            )
        );

        ModerationActionTakenEvent published = bus.EventsOf<ModerationActionTakenEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.ActionType.Should().Be("emoteonly");
        published.ModeratorId.Should().Be("424596340");
        published
            .TargetUserId.Should()
            .BeEmpty("a settings-only action has no action-named target object");
        published.Reason.Should().BeNull();
    }

    [Fact]
    public async Task ChannelModerate_RaidAction_PublishesTheRaidSTARTEDEventNotTheExecutedOne()
    {
        Guid tenant = Guid.NewGuid();
        CapturingEventBus bus = new();
        ChannelModerateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                tenant,
                """
                {
                    "broadcaster_user_id": "423374343",
                    "moderator_user_id": "423374343",
                    "action": "raid",
                    "ban": null,
                    "raid": {
                        "user_id": "141981764",
                        "user_login": "twitchdev",
                        "user_name": "TwitchDev",
                        "viewer_count": 42
                    }
                }
                """
            )
        );

        // The generic moderation feed still fires…
        bus.EventsOf<ModerationActionTakenEvent>()
            .Should()
            .ContainSingle()
            .Which.ActionType.Should()
            .Be("raid");
        // …AND the split carries the target + viewer count — as the raid STARTING.
        OutgoingRaidStartedEvent starting = bus.EventsOf<OutgoingRaidStartedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        starting.BroadcasterId.Should().Be(tenant);
        starting.ToUserId.Should().Be("141981764");
        starting.ToLogin.Should().Be("twitchdev");
        starting.ToDisplayName.Should().Be("TwitchDev");
        starting.ViewerCount.Should().Be(42);

        // The one that matters: this action means the COUNTDOWN began, not that the raid happened. It used
        // to publish OutgoingRaidEvent, so the raid-committed pipeline stopped the stream here — at the
        // start of the countdown, killing the outro and the raid with it.
        bus.EventsOf<OutgoingRaidEvent>()
            .Should()
            .BeEmpty(
                "starting a raid is not the raid executing — the executed one comes from the from_-keyed "
                    + "channel.raid subscription"
            );
    }

    [Fact]
    public async Task ChannelModerate_UnraidAction_DoesNotPublishAnOutgoingRaid()
    {
        Guid tenant = Guid.NewGuid();
        CapturingEventBus bus = new();
        ChannelModerateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                tenant,
                """
                {
                    "broadcaster_user_id": "423374343",
                    "moderator_user_id": "423374343",
                    "action": "unraid",
                    "unraid": {
                        "user_id": "141981764",
                        "user_login": "twitchdev",
                        "user_name": "TwitchDev"
                    }
                }
                """
            )
        );

        bus.EventsOf<ModerationActionTakenEvent>().Should().ContainSingle();
        bus.EventsOf<OutgoingRaidEvent>().Should().BeEmpty("cancelling a raid is not raiding out");
    }

    private static async Task<ModerationActionTakenEvent> Moderate(string payload)
    {
        CapturingEventBus bus = new();
        await new ChannelModerateTranslator(bus, Clock).TranslateAsync(
            Notification(Guid.NewGuid(), payload)
        );
        return bus.EventsOf<ModerationActionTakenEvent>().Should().ContainSingle().Subject;
    }

    [Fact]
    public async Task ChannelModerate_TimeoutAction_LiftsSecondsUntilExpiry()
    {
        ModerationActionTakenEvent published = await Moderate(
            """
            {"moderator_user_id":"1","action":"timeout","timeout":{"user_id":"9","reason":"spam","expires_at":"2026-06-20T12:10:00Z"}}
            """
        );

        published.TargetUserId.Should().Be("9");
        published.DetailSeconds.Should().Be(600);
        published.DetailText.Should().BeNull();
    }

    [Fact]
    public async Task ChannelModerate_SlowAction_LiftsWaitSeconds()
    {
        ModerationActionTakenEvent published = await Moderate(
            """
            {"moderator_user_id":"1","action":"slow","slow":{"wait_time_seconds":30}}
            """
        );

        published.DetailSeconds.Should().Be(30);
    }

    [Fact]
    public async Task ChannelModerate_FollowersAction_LiftsFollowDurationAsSeconds()
    {
        ModerationActionTakenEvent published = await Moderate(
            """
            {"moderator_user_id":"1","action":"followers","followers":{"follow_duration_minutes":15}}
            """
        );

        published.DetailSeconds.Should().Be(900);
    }

    [Theory]
    [InlineData("approve_unban_request")]
    [InlineData("deny_unban_request")]
    public async Task ChannelModerate_UnbanRequestActions_ReadTheUnbanRequestObject(string action)
    {
        ModerationActionTakenEvent published = await Moderate(
            $$$"""
            {"moderator_user_id":"1","action":"{{{action}}}","unban_request":{"is_approved":true,"user_id":"77","moderator_message":"welcome back"}}
            """
        );

        published.ActionType.Should().Be(action);
        published.TargetUserId.Should().Be("77");
        published.DetailText.Should().Be("welcome back");
    }

    [Theory]
    [InlineData("add_blocked_term")]
    [InlineData("remove_blocked_term")]
    [InlineData("add_permitted_term")]
    [InlineData("remove_permitted_term")]
    public async Task ChannelModerate_TermActions_ReadTheAutomodTermsObject(string action)
    {
        ModerationActionTakenEvent published = await Moderate(
            $$$"""
            {"moderator_user_id":"1","action":"{{{action}}}","automod_terms":{"action":"add","list":"blocked","terms":["foo","bar"],"from_automod":false}}
            """
        );

        published.DetailText.Should().Be("foo, bar");
        published.DetailSeconds.Should().BeNull();
    }
}
