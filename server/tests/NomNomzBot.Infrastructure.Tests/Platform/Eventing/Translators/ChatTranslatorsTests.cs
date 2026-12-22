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
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Engagement.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Infrastructure.Platform.Eventing.Translators;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing.Translators;

/// <summary>
/// Behaviour tests for the chat fan-out translators. Each feeds a realistic raw EventSub payload through a
/// translator and asserts the consequence: the correct domain event type published, carrying the parsed fields,
/// the resolved tenant, and the injected clock. The hot-path <c>channel.chat.message</c> translator is exercised
/// across fragments, badge→role derivation, a reply, and a cheer.
/// </summary>
public sealed class ChatTranslatorsTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));

    private static readonly Guid Tenant = Guid.NewGuid();

    private static EventSubNotification Notification(string subscriptionType, string payload)
    {
        using JsonDocument doc = JsonDocument.Parse(payload);
        return new()
        {
            MessageId = "msg-1",
            MessageTimestamp = new(2026, 6, 20, 11, 30, 0, TimeSpan.Zero),
            SubscriptionType = subscriptionType,
            SubscriptionVersion = "1",
            SubscriptionId = "test-subscription",
            BroadcasterId = Tenant,
            TwitchBroadcasterUserId = "broadcaster-99",
            Event = doc.RootElement.Clone(),
        };
    }

    /// <summary>A guard stub that never suppresses — models "no dedicated bot, no marker on this line".</summary>
    private static NomNomzBot.Application.Contracts.Chat.IBotSelfEchoGuard NeverSuppressGuard()
    {
        NomNomzBot.Application.Contracts.Chat.IBotSelfEchoGuard guard =
            Substitute.For<NomNomzBot.Application.Contracts.Chat.IBotSelfEchoGuard>();
        guard
            .ShouldSuppressAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(false);
        return guard;
    }

    [Fact]
    public async Task ChatMessage_FromARelayAccount_PublishesOnlyTheRelayedEvent()
    {
        CapturingEventBus bus = new();
        NomNomzBot.Application.Chat.Services.IChatRelayAccountService relays =
            Substitute.For<NomNomzBot.Application.Chat.Services.IChatRelayAccountService>();
        relays.IsRelayAsync(Tenant, "twitch", "777", Arg.Any<CancellationToken>()).Returns(true);
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create(),
            relays
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "777",
                    "chatter_user_login": "restreambot",
                    "chatter_user_name": "RestreamBot",
                    "message_id": "relay-1",
                    "message_type": "text",
                    "message": { "text": "[YouTube] viewer: !points", "fragments": [] },
                    "badges": []
                }
                """
            )
        );

        bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .BeEmpty("a relayed copy must never reach commands, currency or metrics");
        RelayedChatMessageReceivedEvent relayed = bus.EventsOf<RelayedChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        relayed.BroadcasterId.Should().Be(Tenant);
        relayed.IsChannelIngress.Should().BeTrue();
        relayed.Line.MessageId.Should().Be("relay-1");
        relayed.Line.Message.Should().Be("[YouTube] viewer: !points");
    }

    [Fact]
    public async Task ChatMessage_PlainText_PublishesReceivedEvent_WithFragmentsAndTenant()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "cool_user",
                    "chatter_user_name": "Cool_User",
                    "message_id": "abc-123",
                    "color": "#FF0000",
                    "message_type": "text",
                    "message": {
                        "text": "hello world Kappa",
                        "fragments": [
                            { "type": "text", "text": "hello world " },
                            {
                                "type": "emote",
                                "text": "Kappa",
                                "emote": { "id": "25", "emote_set_id": "0", "owner_id": "twitch", "format": ["static", "animated"] }
                            }
                        ]
                    },
                    "badges": []
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant, "the dispatcher resolved the tenant");
        published.TwitchBroadcasterId.Should().Be("broadcaster-99");
        published.OccurredAt.Should().Be(Clock.GetUtcNow());
        published.MessageId.Should().Be("abc-123");
        published.UserId.Should().Be("555");
        published.UserLogin.Should().Be("cool_user");
        published.UserDisplayName.Should().Be("Cool_User");
        published.Message.Should().Be("hello world Kappa");
        published.ColorHex.Should().Be("#FF0000");
        published.MessageType.Should().Be("text");
        published.Bits.Should().Be(0);

        published.Fragments.Should().HaveCount(2);
        published.Fragments[0].Type.Should().Be("text");
        published.Fragments[0].Text.Should().Be("hello world ");

        ChatMessageFragment emote = published.Fragments[1];
        emote.Type.Should().Be("emote");
        emote.Text.Should().Be("Kappa");
        emote.EmoteId.Should().Be("25");
        emote.EmoteSetId.Should().Be("0");
        emote.EmoteOwnerId.Should().Be("twitch");
        emote.EmoteFormats.Should().Equal("static", "animated");
    }

    [Theory]
    [InlineData("power_ups_message_effect", "\"rainbow-eclipse\"", "rainbow-eclipse")]
    [InlineData("power_ups_message_effect", "\"a-future-effect\"", "a-future-effect")]
    [InlineData("text", "null", null)]
    public async Task ChatMessage_KeepsTheMessageEffectNameExactlyAsTwitchSendsIt(
        string expectedType,
        string animationIdJson,
        string? expectedAnimationId
    )
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                $$"""
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "cool_user",
                    "chatter_user_name": "Cool_User",
                    "message_id": "abc-effect",
                    "color": "#FF0000",
                    "message": { "text": "hello", "fragments": [ { "type": "text", "text": "hello" } ] },
                    "badges": [],
                    "message_type": "{{expectedType}}",
                    "channel_points_animation_id": {{animationIdJson}}
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.MessageType.Should().Be(expectedType);
        published.AnimationId.Should().Be(expectedAnimationId);
    }

    [Fact]
    public async Task ChatMessage_the_bot_sent_itself_is_published_only_as_a_bot_line_with_clean_text()
    {
        // S009: a line the bot itself emitted (the guard says so) must never re-enter as a fresh trigger —
        // proven at the ingest seam by a guard stubbed to say so, independent of WHY it does.
        CapturingEventBus bus = new();
        NomNomzBot.Application.Contracts.Chat.IBotSelfEchoGuard guard =
            Substitute.For<NomNomzBot.Application.Contracts.Chat.IBotSelfEchoGuard>();
        guard
            .ShouldSuppressAsync(
                Tenant,
                AuthEnums.Platform.Twitch,
                "555",
                BotEmittedLine.Stamp("!cmd try again"),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            guard,
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                $$"""
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "cool_user",
                    "chatter_user_name": "Cool_User",
                    "message_id": "abc-123",
                    "message_type": "text",
                    "message": {
                        "text": "{{BotEmittedLine.Marker}}!cmd try again",
                        "fragments": [ { "type": "text", "text": "{{BotEmittedLine.Marker}}!cmd try again" } ]
                    },
                    "badges": []
                }
                """
            )
        );

        bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .BeEmpty("the self-echo guard flagged this line as the bot's own voice");
        ChatMessageReceivedEvent line = bus.EventsOf<BotChatLineReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject.Line;
        line.MessageId.Should().Be("abc-123");
        line.UserDisplayName.Should().Be("Cool_User");
        line.Message.Should().Be("!cmd try again");
        line.Fragments.Should().ContainSingle().Which.Text.Should().Be("!cmd try again");
    }

    [Fact]
    public async Task ChatMessage_SelfHostOwnerTypingACommand_IsHonoured_WhenTheGuardDoesNotSuppress()
    {
        // The regression that matters most (D5): on self-host, before a dedicated bot account is
        // connected, the bot types as the streamer's OWN account — so a real command the streamer types
        // themselves must still publish, even though the sender id is the same one a bot-emitted line
        // would carry. NeverSuppressGuard() models "no dedicated bot, no marker on this line".
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "streamer_own_account",
                    "chatter_user_name": "Streamer_Own_Account",
                    "message_id": "abc-124",
                    "message_type": "text",
                    "message": { "text": "!cmd", "fragments": [ { "type": "text", "text": "!cmd" } ] },
                    "badges": [ { "set_id": "broadcaster", "id": "1", "info": "" } ]
                }
                """
            )
        );

        bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle("the streamer's own human line is a real command, not the bot's echo")
            .Which.Message.Should()
            .Be("!cmd");
    }

    [Fact]
    public async Task ChatMessage_SharedChat_KeepsThisChannelsRolesAndCarriesSourceBadges()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "source_broadcaster_user_id": "other-7",
                    "source_broadcaster_user_name": "Other_Channel",
                    "chatter_user_id": "555",
                    "chatter_user_login": "shared_viewer",
                    "chatter_user_name": "Shared_Viewer",
                    "message_id": "shared-1",
                    "message_type": "text",
                    "message": { "text": "hi", "fragments": [ { "type": "text", "text": "hi" } ] },
                    "badges": [ { "set_id": "moderator", "id": "1", "info": "" } ],
                    "source_badges": [ { "set_id": "vip", "id": "1", "info": "" } ]
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>().Single();
        published.IsModerator.Should().BeTrue();
        published.IsVip.Should().BeFalse();
        published.Badges.Select(b => b.SetId).Should().Equal("moderator");
        published.SourceBadges.Should().NotBeNull();
        published.SourceBadges!.Select(b => b.SetId).Should().Equal("vip");
    }

    [Fact]
    public async Task ChatMessage_NullSourceBadges_LeavesSourceBadgesNull()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "plain_viewer",
                    "chatter_user_name": "Plain_Viewer",
                    "message_id": "plain-1",
                    "message_type": "text",
                    "message": { "text": "hi", "fragments": [ { "type": "text", "text": "hi" } ] },
                    "badges": [ { "set_id": "subscriber", "id": "1", "info": "3" } ],
                    "source_badges": null
                }
                """
            )
        );

        bus.EventsOf<ChatMessageReceivedEvent>().Single().SourceBadges.Should().BeNull();
    }

    [Fact]
    public async Task ChatMessage_DerivesRoleFlags_FromBadgeSetIds()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "chatter_user_id": "1",
                    "chatter_user_login": "mod_sub",
                    "chatter_user_name": "Mod_Sub",
                    "message_id": "m2",
                    "message": { "text": "hi", "fragments": [ { "type": "text", "text": "hi" } ] },
                    "badges": [
                        { "set_id": "moderator", "id": "1", "info": "" },
                        { "set_id": "subscriber", "id": "12", "info": "12" }
                    ]
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.Badges.Should().HaveCount(2);
        published.Badges[0].Should().Be(new ChatBadge("moderator", "1", ""));
        published.Badges[1].Should().Be(new ChatBadge("subscriber", "12", "12"));
        published.IsModerator.Should().BeTrue("a moderator badge is present");
        published.IsSubscriber.Should().BeTrue("a subscriber badge is present");
        published.IsVip.Should().BeFalse();
        published.IsBroadcaster.Should().BeFalse();
    }

    [Fact]
    public async Task ChatMessage_ArtistBadge_SetsIsArtistAndNothingElse()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "chatter_user_id": "1",
                    "chatter_user_login": "drawer",
                    "chatter_user_name": "Drawer",
                    "message_id": "m-art",
                    "message": { "text": "hi", "fragments": [ { "type": "text", "text": "hi" } ] },
                    "badges": [ { "set_id": "artist-badge", "id": "1", "info": "" } ]
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.IsArtist.Should().BeTrue("the artist-badge set is present");
        published.IsVip.Should().BeFalse();
        published.IsModerator.Should().BeFalse();
        published.IsSubscriber.Should().BeFalse();
    }

    [Fact]
    public async Task ChatMessage_FounderBadge_CountsAsSubscriber()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "chatter_user_id": "1",
                    "chatter_user_login": "founder_user",
                    "chatter_user_name": "Founder_User",
                    "message_id": "m3",
                    "message": { "text": "yo", "fragments": [ { "type": "text", "text": "yo" } ] },
                    "badges": [
                        { "set_id": "broadcaster", "id": "1" },
                        { "set_id": "founder", "id": "0" }
                    ]
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.IsBroadcaster.Should().BeTrue();
        published.IsSubscriber.Should().BeTrue("a founder badge implies subscriber status");
    }

    [Fact]
    public async Task ChatMessage_Reply_PublishesParentFields()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "chatter_user_id": "9",
                    "chatter_user_login": "replier",
                    "chatter_user_name": "Replier",
                    "message_id": "reply-1",
                    "message": { "text": "@Streamer nice", "fragments": [ { "type": "text", "text": "@Streamer nice" } ] },
                    "badges": [],
                    "reply": {
                        "parent_message_id": "parent-77",
                        "parent_message_body": "original message",
                        "parent_user_id": "100",
                        "parent_user_name": "Streamer",
                        "parent_user_login": "streamer",
                        "thread_parent_message_id": "root-11"
                    }
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.ReplyParentMessageId.Should().Be("parent-77");
        published.ReplyThreadParentMessageId.Should().Be("root-11");
        published.ReplyParentMessageBody.Should().Be("original message");
        published.ReplyParentUserName.Should().Be("Streamer");
        published.ReplyParentUserLogin.Should().Be("streamer");
    }

    [Fact]
    public async Task ChatMessage_Cheer_PublishesBits()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "chatter_user_id": "7",
                    "chatter_user_login": "cheerer",
                    "chatter_user_name": "Cheerer",
                    "message_id": "cheer-1",
                    "message": {
                        "text": "Cheer100 nice stream",
                        "fragments": [
                            {
                                "type": "cheermote",
                                "text": "Cheer100",
                                "cheermote": { "prefix": "Cheer", "bits": 100, "tier": 1 }
                            },
                            { "type": "text", "text": " nice stream" }
                        ]
                    },
                    "badges": [],
                    "cheer": { "bits": 100 }
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.Bits.Should().Be(100);
        published.Fragments[0].Type.Should().Be("cheermote");
        published.Fragments[0].CheermotePrefix.Should().Be("Cheer");
        published.Fragments[0].CheermoteBits.Should().Be(100);
        published.Fragments[0].CheermoteTier.Should().Be(1);
    }

    [Fact]
    public async Task ChatMessage_NativeGif_PublishesGifFragmentWithTheRealUrl()
    {
        // Payload copied verbatim from the live message 7ddc043f (2026-09-06): Twitch's native chat GIF
        // (GIPHY-backed, Tier 2+ subscriber feature) delivers a "gif" fragment whose payload already carries a
        // directly-fetchable url — there is no separate resolve step. The id field is `id`, NOT `gif_id`
        // (dev.twitch.tv EventSub reference, "Gif" object), which is what the first cut read.
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "chatter_user_id": "9001",
                    "chatter_user_login": "kanawanagasaki",
                    "chatter_user_name": "Kanawanagasaki",
                    "message_id": "gif-1",
                    "message": {
                        "text": "[Umaru-Chan Ramen GIF by HIDIVE]",
                        "fragments": [
                            {
                                "type": "gif",
                                "text": "[Umaru-Chan Ramen GIF by HIDIVE]",
                                "cheermote": null,
                                "emote": null,
                                "mention": null,
                                "gif": { "id": "U6kGxfqszGeUBFnOT8", "url": "https://media2.giphy.com/media/U6kGxfqszGeUBFnOT8/giphy.gif?cid=095d7a5d&ep=v1_gifs_search&rid=giphy.gif&ct=g" }
                            }
                        ]
                    },
                    "badges": []
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        ChatMessageFragment gif = published.Fragments.Should().ContainSingle().Subject;
        gif.Type.Should().Be("gif");
        gif.Text.Should().Be("[Umaru-Chan Ramen GIF by HIDIVE]");
        gif.GifId.Should().Be("U6kGxfqszGeUBFnOT8");
        gif.GifUrl.Should()
            .Be(
                "https://media2.giphy.com/media/U6kGxfqszGeUBFnOT8/giphy.gif?cid=095d7a5d&ep=v1_gifs_search&rid=giphy.gif&ct=g"
            );
    }

    [Fact]
    public async Task ChatMessage_Mention_PublishesMentionFragment()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "chatter_user_id": "8",
                    "chatter_user_login": "mentioner",
                    "chatter_user_name": "Mentioner",
                    "message_id": "mention-1",
                    "message": {
                        "text": "@Friend hi",
                        "fragments": [
                            {
                                "type": "mention",
                                "text": "@Friend",
                                "mention": { "user_id": "200", "user_login": "friend", "user_name": "Friend" }
                            },
                            { "type": "text", "text": " hi" }
                        ]
                    },
                    "badges": []
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        ChatMessageFragment mention = published.Fragments[0];
        mention.Type.Should().Be("mention");
        mention.MentionUserId.Should().Be("200");
        mention.MentionUserLogin.Should().Be("friend");
        mention.MentionUserName.Should().Be("Friend");
    }

    [Fact]
    public async Task ChatMessage_NoTextField_ConcatenatesFragmentTexts()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageTranslator translator = new(
            bus,
            Clock,
            Substitute.For<NomNomzBot.Domain.Platform.Interfaces.IChannelRegistry>(),
            NeverSuppressGuard(),
            PassThroughChatColors.Create()
        );

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message",
                """
                {
                    "chatter_user_id": "8",
                    "chatter_user_login": "u",
                    "chatter_user_name": "U",
                    "message_id": "concat-1",
                    "message": {
                        "fragments": [
                            { "type": "text", "text": "part one " },
                            { "type": "text", "text": "part two" }
                        ]
                    },
                    "badges": []
                }
                """
            )
        );

        ChatMessageReceivedEvent published = bus.EventsOf<ChatMessageReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published
            .Message.Should()
            .Be("part one part two", "an absent text field falls back to joined fragment texts");
    }

    [Fact]
    public async Task ChatMessageDelete_PublishesDeletedEvent_WithTarget()
    {
        CapturingEventBus bus = new();
        ChannelChatMessageDeleteTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.message_delete",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "target_user_id": "321",
                    "target_user_name": "Naughty",
                    "target_user_login": "naughty",
                    "message_id": "del-1"
                }
                """
            )
        );

        ChatMessageDeletedEvent published = bus.EventsOf<ChatMessageDeletedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        published.OccurredAt.Should().Be(Clock.GetUtcNow());
        published.MessageId.Should().Be("del-1");
        published.TargetUserId.Should().Be("321");
    }

    [Fact]
    public async Task ChatClear_PublishesClearedEvent()
    {
        CapturingEventBus bus = new();
        ChannelChatClearTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.clear",
                """{ "broadcaster_user_id": "broadcaster-99", "broadcaster_user_login": "streamer", "broadcaster_user_name": "Streamer" }"""
            )
        );

        ChatClearedEvent published = bus.EventsOf<ChatClearedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        published.OccurredAt.Should().Be(Clock.GetUtcNow());
    }

    [Fact]
    public async Task ChatClearUserMessages_PublishesTargetedClearEvent()
    {
        CapturingEventBus bus = new();
        ChannelChatClearUserMessagesTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.clear_user_messages",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "target_user_id": "777",
                    "target_user_name": "Spammer",
                    "target_user_login": "spammer"
                }
                """
            )
        );

        ChatUserMessagesClearedEvent published = bus.EventsOf<ChatUserMessagesClearedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        published.OccurredAt.Should().Be(Clock.GetUtcNow());
        published.TargetUserId.Should().Be("777");
        published.TargetUserDisplayName.Should().Be("Spammer");
        published.TargetUserLogin.Should().Be("spammer");
    }

    [Fact]
    public async Task ChatNotification_Resub_PublishesNoticeWithSystemMessageAndText()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "42",
                    "chatter_user_login": "loyal_fan",
                    "chatter_user_name": "Loyal_Fan",
                    "chatter_is_anonymous": false,
                    "notice_type": "resub",
                    "system_message": "Loyal_Fan subscribed at Tier 1. They've subscribed for 12 months!",
                    "message_id": "notif-1",
                    "message": {
                        "text": "love this stream",
                        "fragments": [ { "type": "text", "text": "love this stream" } ]
                    }
                }
                """
            )
        );

        ChatNotificationEvent published = bus.EventsOf<ChatNotificationEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        published.OccurredAt.Should().Be(Clock.GetUtcNow());
        published.ChatterUserId.Should().Be("42");
        published.ChatterDisplayName.Should().Be("Loyal_Fan");
        published.ChatterLogin.Should().Be("loyal_fan");
        published.IsAnonymous.Should().BeFalse();
        published.NoticeType.Should().Be("resub");
        published
            .SystemMessage.Should()
            .Be("Loyal_Fan subscribed at Tier 1. They've subscribed for 12 months!");
        published.MessageText.Should().Be("love this stream");
        published.MessageId.Should().Be("notif-1");
    }

    [Fact]
    public async Task ChatNotification_AnonymousGift_PublishesAnonymousFlag()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "chatter_user_id": "",
                    "chatter_user_login": "",
                    "chatter_user_name": "",
                    "chatter_is_anonymous": true,
                    "notice_type": "community_sub_gift",
                    "system_message": "An anonymous user gifted 5 subs!",
                    "message_id": "notif-2",
                    "message": { "text": "", "fragments": [] }
                }
                """
            )
        );

        ChatNotificationEvent published = bus.EventsOf<ChatNotificationEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.IsAnonymous.Should().BeTrue();
        published.NoticeType.Should().Be("community_sub_gift");
        published.MessageText.Should().BeEmpty();
    }

    [Fact]
    public async Task ChatNotification_SharedCommunityGift_PreservesCountAndSource()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "chatter_user_id": "42",
                    "chatter_user_login": "viewer",
                    "chatter_user_name": "Viewer",
                    "notice_type": "shared_chat_community_sub_gift",
                    "system_message": "Viewer gifted 5 subs",
                    "message_id": "gift-5",
                    "message": { "text": "", "fragments": [] },
                    "shared_chat_community_sub_gift": { "cumulative_total": 5 },
                    "source_broadcaster_user_id": "source-1",
                    "source_broadcaster_user_name": "Other Stream"
                }
                """
            )
        );

        ChatNotificationEvent notice = bus.EventsOf<ChatNotificationEvent>().Single();
        notice.GiftCount.Should().Be(5);
        notice.SourceChannelId.Should().Be("source-1");
        notice.SourceChannelName.Should().Be("Other Stream");
    }

    [Fact]
    public async Task ChatSettingsUpdate_ModesOn_PublishesDurations()
    {
        CapturingEventBus bus = new();
        ChannelChatSettingsUpdateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat_settings.update",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "emote_mode": true,
                    "follower_mode": true,
                    "follower_mode_duration_minutes": 30,
                    "slow_mode": true,
                    "slow_mode_wait_time_seconds": 10,
                    "subscriber_mode": false,
                    "unique_chat_mode": true
                }
                """
            )
        );

        ChatSettingsUpdatedEvent published = bus.EventsOf<ChatSettingsUpdatedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        published.EmoteMode.Should().BeTrue();
        published.FollowerMode.Should().BeTrue();
        published.FollowerModeDurationMinutes.Should().Be(30);
        published.SlowMode.Should().BeTrue();
        published.SlowModeWaitSeconds.Should().Be(10);
        published.SubscriberMode.Should().BeFalse();
        published.UniqueChatMode.Should().BeTrue();
    }

    [Fact]
    public async Task ChatSettingsUpdate_ModesOff_NullsDurations()
    {
        CapturingEventBus bus = new();
        ChannelChatSettingsUpdateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat_settings.update",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "emote_mode": false,
                    "follower_mode": false,
                    "slow_mode": false,
                    "subscriber_mode": false,
                    "unique_chat_mode": false
                }
                """
            )
        );

        ChatSettingsUpdatedEvent published = bus.EventsOf<ChatSettingsUpdatedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.FollowerMode.Should().BeFalse();
        published
            .FollowerModeDurationMinutes.Should()
            .BeNull("the duration is null when follower mode is off");
        published.SlowMode.Should().BeFalse();
        published.SlowModeWaitSeconds.Should().BeNull("the wait is null when slow mode is off");
    }

    [Fact]
    public async Task ChatUserMessageHold_PublishesHeldEvent()
    {
        CapturingEventBus bus = new();
        ChannelChatUserMessageHoldTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.user_message_hold",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "user_id": "888",
                    "user_login": "held_user",
                    "user_name": "Held_User",
                    "message_id": "hold-1",
                    "message": { "text": "suspicious text", "fragments": [ { "type": "text", "text": "suspicious text" } ] }
                }
                """
            )
        );

        ChatUserMessageHeldEvent published = bus.EventsOf<ChatUserMessageHeldEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        published.OccurredAt.Should().Be(Clock.GetUtcNow());
        published.UserId.Should().Be("888");
        published.UserDisplayName.Should().Be("Held_User");
        published.UserLogin.Should().Be("held_user");
        published.MessageId.Should().Be("hold-1");
        published.Text.Should().Be("suspicious text");
    }

    [Fact]
    public async Task ChatUserMessageUpdate_PublishesUpdatedEvent_WithStatus()
    {
        CapturingEventBus bus = new();
        ChannelChatUserMessageUpdateTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.user_message_update",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "user_id": "888",
                    "user_login": "held_user",
                    "user_name": "Held_User",
                    "status": "approved",
                    "message_id": "hold-1",
                    "message": { "text": "suspicious text", "fragments": [ { "type": "text", "text": "suspicious text" } ] }
                }
                """
            )
        );

        ChatUserMessageUpdatedEvent published = bus.EventsOf<ChatUserMessageUpdatedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        published.Status.Should().Be("approved");
        published.MessageId.Should().Be("hold-1");
        published.UserLogin.Should().Be("held_user");
        published.Text.Should().Be("suspicious text");
    }

    private static string SubGiftNotice(
        string chatterFields,
        bool anonymous,
        string communityGiftId
    ) =>
        $$"""
            {
                "broadcaster_user_id": "broadcaster-99",
                {{chatterFields}}
                "chatter_is_anonymous": {{(anonymous ? "true" : "false")}},
                "message_id": "n-gift",
                "message": { "text": "", "fragments": [] },
                "notice_type": "sub_gift",
                "system_message": "Gifter gifted a Tier 1 sub to Lucky_Viewer!",
                "sub_gift": {
                    "duration_months": 1,
                    "cumulative_total": null,
                    "recipient_user_id": "777",
                    "recipient_user_name": "Lucky_Viewer",
                    "recipient_user_login": "lucky_viewer",
                    "sub_tier": "1000",
                    "community_gift_id": {{communityGiftId}}
                }
            }
            """;

    [Fact]
    public async Task ChatNotification_SubGift_PublishesRecipientPairedWithTheGifter()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                SubGiftNotice(
                    """
                    "chatter_user_id": "555",
                    "chatter_user_login": "generous_gifter",
                    "chatter_user_name": "Generous_Gifter",
                    """,
                    anonymous: false,
                    communityGiftId: "null"
                )
            )
        );

        GiftSubscriptionReceivedEvent published = bus.EventsOf<GiftSubscriptionReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.BroadcasterId.Should().Be(Tenant);
        published.RecipientUserId.Should().Be("777");
        published.RecipientDisplayName.Should().Be("Lucky_Viewer");
        published.GifterUserId.Should().Be("555");
        published.GifterDisplayName.Should().Be("Generous_Gifter");
        published.IsAnonymous.Should().BeFalse();
        published.Tier.Should().Be("1000");
        published.CommunityGiftId.Should().BeNull();
        bus.EventsOf<NewSubscriptionEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task ChatNotification_AnonymousSubGift_HasNoGifterIdentityAndKeepsTheBatchId()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                SubGiftNotice(
                    """
                    "chatter_user_id": "274598607",
                    "chatter_user_login": "ananonymouscheerer",
                    "chatter_user_name": "ananonymouscheerer",
                    """,
                    anonymous: true,
                    communityGiftId: "\"batch-42\""
                )
            )
        );

        GiftSubscriptionReceivedEvent published = bus.EventsOf<GiftSubscriptionReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        published.IsAnonymous.Should().BeTrue();
        published.GifterUserId.Should().BeEmpty();
        published.GifterDisplayName.Should().BeEmpty();
        published.RecipientDisplayName.Should().Be("Lucky_Viewer");
        published.CommunityGiftId.Should().Be("batch-42");
    }

    [Fact]
    public async Task ChatNotification_WatchStreak_PublishesWatchStreakReceivedEvent()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "cool_user",
                    "chatter_user_name": "Cool_User",
                    "chatter_is_anonymous": false,
                    "message_id": "n-1",
                    "message": { "text": "", "fragments": [] },
                    "notice_type": "watch_streak",
                    "system_message": "Cool_User watched 12 streams in a row!",
                    "watch_streak": { "streak_count": 12, "channel_points_awarded": 350 }
                }
                """
            )
        );

        WatchStreakReceivedEvent published = bus.EventsOf<WatchStreakReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        published.UserDisplayName.Should().Be("Cool_User");
        published.UserLogin.Should().Be("cool_user");
        published.StreakMonths.Should().Be(12);
        published.ChannelPointsEarned.Should().Be(350);
        published.CustomMessage.Should().BeNull();
    }

    // 2026-11-01: bamo's streak message held another channel's emote. The event kept only the text, so neither
    // the live line nor a replay could tell "bamo16CatSmoke" was an emote and the voice read the prefix out.
    [Fact]
    public async Task ChatNotification_WatchStreakWithEmotes_KeepsTheNamesOfTheChannelEmotesNotTheGlobalOnes()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "bamo16",
                    "chatter_user_name": "Bamo16",
                    "chatter_is_anonymous": false,
                    "message_id": "n-2",
                    "message": {
                        "text": "I only have 3 bamo16CatSmoke Kappa",
                        "fragments": [
                            { "type": "text", "text": "I only have 3 ", "emote": null },
                            { "type": "emote", "text": "bamo16CatSmoke",
                              "emote": { "id": "e1", "emote_set_id": "470377551", "owner_id": "555" } },
                            { "type": "text", "text": " ", "emote": null },
                            { "type": "emote", "text": "Kappa",
                              "emote": { "id": "25", "emote_set_id": "0", "owner_id": "twitch" } }
                        ]
                    },
                    "notice_type": "watch_streak",
                    "system_message": "Bamo16 watched 3 streams in a row!",
                    "watch_streak": { "streak_count": 3, "channel_points_awarded": 350 }
                }
                """
            )
        );

        bus.EventsOf<WatchStreakReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject.MessageEmotes.Should()
            .Equal("bamo16CatSmoke");
    }

    [Fact]
    public async Task ChatNotification_WatchStreakWithSharedMessage_CarriesTheViewersTextAsCustomMessage()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "cool_user",
                    "chatter_user_name": "Cool_User",
                    "chatter_is_anonymous": false,
                    "message_id": "n-2",
                    "message": {
                        "text": "never missing a stream",
                        "fragments": [ { "type": "text", "text": "never missing a stream" } ]
                    },
                    "notice_type": "watch_streak",
                    "system_message": "Cool_User watched 12 streams in a row!",
                    "watch_streak": { "streak_count": 12, "channel_points_awarded": 350 }
                }
                """
            )
        );

        WatchStreakReceivedEvent published = bus.EventsOf<WatchStreakReceivedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.CustomMessage.Should().Be("never missing a stream");
    }

    [Fact]
    public async Task ChatNotification_NonWatchStreak_DoesNotPublishWatchStreak()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "555",
                    "chatter_user_login": "cool_user",
                    "chatter_user_name": "Cool_User",
                    "chatter_is_anonymous": false,
                    "message_id": "n-2",
                    "message": { "text": "", "fragments": [] },
                    "notice_type": "raid",
                    "system_message": "Raiders incoming!"
                }
                """
            )
        );

        bus.EventsOf<WatchStreakReceivedEvent>().Should().BeEmpty();
        bus.EventsOf<ChatNotificationEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task ChatNotification_Modiversary_PublishesTheModsAnniversaryWithItsMonthCount()
    {
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "42660213",
                    "chatter_user_login": "dukasoft",
                    "chatter_user_name": "DukaSoft",
                    "chatter_is_anonymous": false,
                    "message_id": "n-3",
                    "message": { "text": "still here", "fragments": [] },
                    "notice_type": "modiversary",
                    "system_message": "DukaSoft has been a moderator for 84 months!",
                    "modiversary": { "months": 84 }
                }
                """
            )
        );

        ModiversaryReachedEvent published = bus.EventsOf<ModiversaryReachedEvent>()
            .Should()
            .ContainSingle()
            .Subject;

        published.BroadcasterId.Should().Be(Tenant);
        // The mod's PLATFORM id, because that is the key their song-request history is written under — the
        // celebration reads that history, so an event carrying only a display name could never find it.
        published.ViewerExternalUserId.Should().Be("42660213");
        published.ViewerDisplayName.Should().Be("DukaSoft");
        published.ViewerLogin.Should().Be("dukasoft");
        // Twitch carries the count as a typed field. Reading it out of system_message (what the legacy bot
        // did) breaks the moment Twitch rewords the sentence or the viewer's locale changes it.
        published.Months.Should().Be(84);
    }

    [Fact]
    public async Task ChatNotification_BroadcastersOwnModiversary_IsNotCelebrated()
    {
        // A broadcaster is a moderator of their own channel and Twitch fires the notice for them too. Left
        // unguarded, the channel throws itself a party and queues the streamer their own top track.
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "chatter_user_id": "broadcaster-99",
                    "chatter_user_login": "stoney_eagle",
                    "chatter_user_name": "Stoney_Eagle",
                    "chatter_is_anonymous": false,
                    "message_id": "n-4",
                    "message": { "text": "", "fragments": [] },
                    "notice_type": "modiversary",
                    "system_message": "Stoney_Eagle has been a moderator for 120 months!",
                    "modiversary": { "months": 120 }
                }
                """
            )
        );

        bus.EventsOf<ModiversaryReachedEvent>().Should().BeEmpty();
        // The notice itself still reaches chat consumers — only the celebration is withheld.
        bus.EventsOf<ChatNotificationEvent>().Should().ContainSingle();
    }

    [Fact]
    public async Task ChatNotification_SharedChatModiversary_IsNotCelebratedHere()
    {
        // shared_chat_* means the notice happened in ANOTHER channel of a shared session and is merely being
        // shown here. That mod is not this channel's mod, so celebrating it would queue a stranger's track
        // into this stream and shout out someone who moderates elsewhere.
        CapturingEventBus bus = new();
        ChannelChatNotificationTranslator translator = new(bus, Clock);

        await translator.TranslateAsync(
            Notification(
                "channel.chat.notification",
                """
                {
                    "broadcaster_user_id": "broadcaster-99",
                    "source_broadcaster_user_id": "other-channel-7",
                    "chatter_user_id": "555",
                    "chatter_user_login": "cool_user",
                    "chatter_user_name": "Cool_User",
                    "chatter_is_anonymous": false,
                    "message_id": "n-5",
                    "message": { "text": "", "fragments": [] },
                    "notice_type": "shared_chat_modiversary",
                    "system_message": "Cool_User has been a moderator for 30 months!",
                    "shared_chat_modiversary": { "months": 30 }
                }
                """
            )
        );

        bus.EventsOf<ModiversaryReachedEvent>().Should().BeEmpty();
    }
}
