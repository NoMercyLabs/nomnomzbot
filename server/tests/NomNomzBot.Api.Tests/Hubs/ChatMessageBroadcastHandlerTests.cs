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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Api.Tests.Controllers;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Chat;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves <see cref="ChatMessageBroadcastHandler"/> carries the GAP E3-2 hub-broadcast-layer enrichment
/// additively on <see cref="DashboardChatMessageDto"/> (avatar/pronouns), alongside the badges/roles it already
/// resolves — populated when the enricher has data, and <c>null</c> (never a crash) when it doesn't.
/// </summary>
public sealed class ChatMessageBroadcastHandlerTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Live_chat_and_public_widgets_receive_only_released_text(bool held)
    {
        Guid channel = Guid.CreateVersion7();
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsChatLineHeldAsync(
                channel,
                "u1",
                "viewer secret",
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(held);
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db),
            heldText
        );

        await handler.HandleAsync(Event(channel, "viewer secret"));

        if (held)
        {
            notifier.ReceivedCalls().Should().BeEmpty();
            widgets.ReceivedCalls().Should().BeEmpty();
        }
        else
        {
            await notifier
                .Received(1)
                .SendChatMessageAsync(
                    channel.ToString(),
                    Arg.Is<DashboardChatMessageDto>(dto => dto.Message == "viewer secret"),
                    Arg.Any<CancellationToken>()
                );
            await widgets
                .Received(1)
                .BroadcastOverlayEventAsync(
                    channel.ToString(),
                    Arg.Is<OverlayEventDto>(overlay => overlay.Payload.Contains("viewer secret")),
                    Arg.Any<CancellationToken>()
                );
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_approved_held_line_reaches_the_dashboard_chat_once_like_a_normal_line(
        bool stillHeld
    )
    {
        Guid channel = Guid.CreateVersion7();
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsChatLineHeldAsync(
                channel,
                "u1",
                "viewer secret",
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(stillHeld);
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            Substitute.For<IWidgetNotifier>(),
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db),
            heldText
        );

        await handler.HandleAsync(
            HeldChatLineReplayedEvent.Of(Event(channel, "viewer secret", messageId: "held-1"))
        );

        IEnumerable<NSubstitute.Core.ICall> sends = notifier
            .ReceivedCalls()
            .Where(call =>
                call.GetMethodInfo().Name == nameof(IDashboardNotifier.SendChatMessageAsync)
            );
        if (stillHeld)
        {
            sends.Should().BeEmpty();
            return;
        }

        object?[] arguments = sends.Should().ContainSingle().Which.GetArguments();
        arguments[0].Should().Be(channel.ToString());
        DashboardChatMessageDto sent = arguments[1]
            .Should()
            .BeOfType<DashboardChatMessageDto>()
            .Subject;
        sent.Id.Should().Be("held-1");
        sent.Message.Should().Be("viewer secret");
        sent.MessageType.Should().Be("text");
    }

    [Theory]
    [InlineData(true, "viewer secret")]
    [InlineData(true, "!so viewer secret")]
    [InlineData(false, "viewer secret")]
    public async Task A_relayed_line_follows_the_same_hold_gate_and_never_reaches_an_overlay(
        bool held,
        string text
    )
    {
        Guid channel = Guid.CreateVersion7();
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        IHeldTextService heldText = Substitute.For<IHeldTextService>();
        heldText
            .IsChatLineHeldAsync(
                channel,
                "u1",
                text,
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(held);
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db),
            heldText
        );

        await handler.HandleAsync(RelayedChatMessageReceivedEvent.Of(Event(channel, text)));

        widgets.ReceivedCalls().Should().BeEmpty();
        if (held)
            notifier.ReceivedCalls().Should().BeEmpty();
        else
            await notifier
                .Received(1)
                .SendChatMessageAsync(
                    channel.ToString(),
                    Arg.Is<DashboardChatMessageDto>(dto =>
                        dto.Message == text && dto.MessageType == "relayed"
                    ),
                    Arg.Any<CancellationToken>()
                );
    }

    [Fact]
    public async Task Message_from_known_chatter_carries_the_enriched_fields()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns(new HubUserEnrichment("Stoney", "https://cdn/avatar.png", "they/them", "Vip"));

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(Event(channel, parentMessageId: "middle", rootMessageId: "root"));

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.AvatarUrl == "https://cdn/avatar.png"
                    && dto.Pronouns == "they/them"
                    && dto.ReplyToMessageId == "middle"
                    && dto.ReplyThreadParentMessageId == "root"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Theory]
    [InlineData("power_ups_message_effect", "rainbow-eclipse")]
    [InlineData("text", null)]
    public async Task The_live_chat_line_carries_the_message_effect_name_of_the_event(
        string messageType,
        string? animationId
    )
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            Substitute.For<IWidgetNotifier>(),
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(
            Event(channel, messageType: messageType, animationId: animationId)
        );

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.MessageType == messageType && dto.AnimationId == animationId
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_chatters_first_line_carries_first_ever_and_a_later_line_does_not()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using ChatControllerTestDbContext chatDb = ChatControllerTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        chatDb.ChatMessages.Add(
            new()
            {
                Id = "older",
                BroadcasterId = channel,
                UserId = "veteran",
                Username = "veteran",
                DisplayName = "Veteran",
                UserType = "viewer",
                Message = "hi",
                Fragments = [],
                Badges = [],
                CreatedAt = now.UtcDateTime.AddDays(-3),
            }
        );
        await chatDb.SaveChangesAsync();

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(chatDb)
        );

        await handler.HandleAsync(Event(channel, messageId: "n1", userId: "newcomer"));
        await handler.HandleAsync(Event(channel, messageId: "v1", userId: "veteran"));

        // The OBS overlay feed is a public link: it never carries the streamer's hints.
        await widgets
            .Received(2)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(e =>
                    e.Type == "ChatMessage"
                    && !e.Payload.Contains("firstEver", StringComparison.OrdinalIgnoreCase)
                ),
                Arg.Any<CancellationToken>()
            );

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.Id == "n1" && dto.Hints != null && dto.Hints.FirstEver
                ),
                Arg.Any<CancellationToken>()
            );
        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.Id == "v1" && dto.Hints != null && !dto.Hints.FirstEver
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_failed_hint_lookup_never_costs_the_chat_line()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        IChatHintService failing = Substitute.For<IChatHintService>();
        failing
            .ResolveAsync(
                Arg.Any<Guid>(),
                Arg.Any<string?>(),
                Arg.Any<IReadOnlyList<ChatHintRequest>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns<Task<IReadOnlyDictionary<string, ChatHints>>>(_ =>
                throw new InvalidOperationException("history is down")
            );
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            Substitute.For<IWidgetNotifier>(),
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            failing
        );

        await handler.HandleAsync(Event(channel));

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto => dto.Id == "m1" && dto.Hints == null),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Message_from_unknown_chatter_carries_null_enrichment_not_a_crash()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(Event(channel));

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.AvatarUrl == null && dto.Pronouns == null
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Message_from_a_chatter_with_a_7TV_paint_carries_its_flattened_CSS_in_the_overlay_payload()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);
        paintResolver
            .ResolveAsync("u1", Arg.Any<CancellationToken>())
            .Returns(
                new ChatPaint
                {
                    Id = "01GHA42XER0001KT343YQ6DM2E",
                    Name = "Ginger Tabby S",
                    BackgroundImage = "linear-gradient(66deg, #CA804EFF 57%, #C89041FF 100%)",
                    Color = "#CA804EFF",
                    TextShadow = "0px 0px 0.5px #000000FF",
                    IsImageOnly = false,
                }
            );

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(Event(channel));

        // Dashboard hub payload: the flattened paint travels as a structured field, not a re-derived one.
        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.Paint != null
                    && dto.Paint.BackgroundImage
                        == "linear-gradient(66deg, #CA804EFF 57%, #C89041FF 100%)"
                    && dto.Paint.TextShadow == "0px 0px 0.5px #000000FF"
                ),
                Arg.Any<CancellationToken>()
            );

        // The chat overlay (chat_box.vue) reads the "ChatMessage" OVERLAY event's serialized JSON, not the
        // dashboard object graph — the DONE-WHEN payload the widget actually receives.
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "ChatMessage"
                    && evt.Payload.Contains(
                        "\"backgroundImage\":\"linear-gradient(66deg, #CA804EFF 57%, #C89041FF 100%)\""
                    )
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Message_from_a_chatter_with_no_7TV_paint_carries_no_paint_field_not_an_empty_one()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);
        paintResolver.ResolveAsync("u1", Arg.Any<CancellationToken>()).Returns((ChatPaint?)null);

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(Event(channel));

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto => dto.Paint == null),
                Arg.Any<CancellationToken>()
            );

        // Serialized to the overlay JSON, an absent Paint must not appear as a stray "paint":{} — that would
        // make chat_box.vue's `l.paint ? ... : ...` branch true for a viewer wearing nothing.
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "ChatMessage" && !evt.Payload.Contains("\"backgroundImage\"")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_youtube_message_broadcasts_raw_fragments_without_twitch_decoration_or_enrichment()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        ChatMessageReceivedEvent evt = new()
        {
            BroadcasterId = channel,
            Provider = AuthEnums.Platform.YouTube,
            MessageId = "yt-m1",
            TwitchBroadcasterId = "UCstreamer",
            UserId = "UCviewer",
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = "hello from youtube",
            Fragments = [new() { Type = "text", Text = "hello from youtube" }],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = true,
            IsBroadcaster = false,
        };

        await handler.HandleAsync(evt);

        // The message reaches the channel group with its raw text fragment and role flags intact…
        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.Id == "yt-m1"
                    && dto.Message == "hello from youtube"
                    && dto.Fragments.Count == 1
                    && dto.Fragments[0].Text == "hello from youtube"
                    && dto.IsModerator
                    && dto.Badges.Count == 0
                ),
                Arg.Any<CancellationToken>()
            );
        // …and no Twitch-keyed adapter ran against the YouTube ids.
        await decorator
            .DidNotReceiveWithAnyArgs()
            .DecorateAsync(default!, Arg.Any<CancellationToken>());
        await enricher
            .DidNotReceiveWithAnyArgs()
            .EnrichAsync(default, default!, default!, Arg.Any<CancellationToken>());
        await paintResolver
            .DidNotReceiveWithAnyArgs()
            .ResolveAsync(default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_message_from_an_artist_reaches_the_dashboard_with_isArtist_set()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        ChatMessageBroadcastHandler handler = new(
            notifier,
            Substitute.For<IChatMessageDecorator>(),
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            Substitute.For<IWidgetNotifier>(),
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = channel,
                Provider = AuthEnums.Platform.YouTube,
                MessageId = "m-artist",
                TwitchBroadcasterId = "UCstreamer",
                UserId = "UCviewer",
                UserDisplayName = "Viewer",
                UserLogin = "viewer",
                Message = "hi",
                Fragments = [new() { Type = "text", Text = "hi" }],
                Badges = [],
                IsSubscriber = false,
                IsVip = false,
                IsArtist = true,
                IsModerator = false,
                IsBroadcaster = false,
            }
        );

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto => dto.Id == "m-artist" && dto.IsArtist),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Message_is_also_pushed_to_overlays_as_a_decorated_ChatMessage_event()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns(new HubUserEnrichment("Stoney", "https://cdn/avatar.png", "they/them", "Vip"));

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(Event(channel));

        // Overlays get a DECORATED "ChatMessage" overlay event — NOT the raw domain event — whose camelCase JSON
        // payload carries the same render-ready fields the dashboard receives, so a chat widget can build a
        // fully-styled bubble (resolved avatar/pronouns/colour/fragments/badges), not just raw text.
        await widgets
            .Received(1)
            .BroadcastOverlayEventAsync(
                channel.ToString(),
                Arg.Is<OverlayEventDto>(evt =>
                    evt.Type == "ChatMessage"
                    && evt.Payload.Contains("\"avatarUrl\":\"https://cdn/avatar.png\"")
                    && evt.Payload.Contains("\"pronouns\":\"they/them\"")
                    && evt.Payload.Contains("\"displayName\":\"Stoney\"")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Message_reaches_only_widgets_subscribed_to_ChatMessage_as_a_widget_event()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        enricher
            .EnrichAsync(channel, "twitch", "u1", Arg.Any<CancellationToken>())
            .Returns((HubUserEnrichment?)null);

        // A chat widget bound to "ChatMessage" (chat_box/emote_wall) and a bystander bound to "follow".
        Widget chatWidget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Chat box",
            IsEnabled = true,
            EventSubscriptions = ["ChatMessage"],
        };
        Widget followWidget = new()
        {
            Id = Guid.NewGuid(),
            BroadcasterId = channel,
            Name = "Follow alert",
            IsEnabled = true,
            EventSubscriptions = ["follow"],
        };
        db.Widgets.AddRange(chatWidget, followWidget);
        await db.SaveChangesAsync();

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(Event(channel));

        // The subscribed widget gets the SAME decorated dto as a "ChatMessage" WidgetEvent — the only frame
        // the overlay host forwards into a widget's sandboxed iframe…
        await widgets
            .Received(1)
            .SendWidgetEventAsync(
                channel.ToString(),
                chatWidget.Id.ToString(),
                Arg.Is<WidgetEventDto>(evt =>
                    evt.EventType == "ChatMessage"
                    && evt.Data is DashboardChatMessageDto
                    && ((DashboardChatMessageDto)evt.Data!).Message == "hello"
                    && ((DashboardChatMessageDto)evt.Data!).DisplayName == "Stoney"
                ),
                Arg.Any<CancellationToken>()
            );
        // …and the chat-hot push never reaches a widget that did not subscribe to it.
        await widgets
            .DidNotReceive()
            .SendWidgetEventAsync(
                channel.ToString(),
                followWidget.Id.ToString(),
                Arg.Any<WidgetEventDto>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_relayed_line_reaches_the_dashboard_typed_as_relayed_and_never_an_overlay()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        ChatMessageBroadcastHandler handler = new(
            notifier,
            Substitute.For<IChatMessageDecorator>(),
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(
            RelayedChatMessageReceivedEvent.Of(
                new()
                {
                    BroadcasterId = channel,
                    Provider = AuthEnums.Platform.YouTube,
                    MessageId = "yt-relay-1",
                    TwitchBroadcasterId = "UCstreamer",
                    UserId = "UCrelay",
                    UserDisplayName = "Relay Bot",
                    UserLogin = "relay bot",
                    Message = "[Twitch] viewer: !points",
                    Fragments = [new() { Type = "text", Text = "[Twitch] viewer: !points" }],
                    Badges = [],
                    IsSubscriber = false,
                    IsVip = false,
                    IsModerator = false,
                    IsBroadcaster = false,
                }
            )
        );

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.Id == "yt-relay-1"
                    && dto.MessageType == RelayedChatMessageReceivedEvent.RelayedMessageType
                    && !dto.IsCommand
                    && dto.Hints == null
                ),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .DidNotReceiveWithAnyArgs()
            .BroadcastOverlayEventAsync(default!, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_bot_line_reaches_the_dashboard_marked_as_the_bots_and_never_an_overlay()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            Substitute.For<IHubUserEnricher>(),
            Substitute.For<ISevenTvUserPaintResolver>(),
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(
            BotChatLineReceivedEvent.Of(Event(channel, "!raid https://twitch.tv/x", "bot-1"))
        );

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.Id == "bot-1"
                    && dto.Message == "!raid https://twitch.tv/x"
                    && dto.BotReplyKind == BotReplyKinds.NeedToKnow
                    && dto.AnswersMessageId == null
                    && !dto.IsCommand
                    && dto.Hints == null
                ),
                Arg.Any<CancellationToken>()
            );
        await widgets
            .DidNotReceiveWithAnyArgs()
            .BroadcastOverlayEventAsync(default!, default!, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Message_starting_with_the_default_prefix_is_flagged_IsCommand()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });

        // No registered ChannelContext (registry.Get returns null) — falls back to the "!" default.
        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            Substitute.For<IChannelRegistry>(),
            new ChatHintService(db)
        );

        await handler.HandleAsync(Event(channel, "!raid"));

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto => dto.IsCommand),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Message_starting_with_the_channels_custom_prefix_is_flagged_IsCommand()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        IHubUserEnricher enricher = Substitute.For<IHubUserEnricher>();
        ISevenTvUserPaintResolver paintResolver = Substitute.For<ISevenTvUserPaintResolver>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();

        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });

        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry
            .Get(channel)
            .Returns(
                new ChannelContext
                {
                    BroadcasterId = channel,
                    TwitchChannelId = "123",
                    ChannelName = "stoney_eagle",
                    CommandPrefix = "?",
                }
            );

        ChatMessageBroadcastHandler handler = new(
            notifier,
            decorator,
            enricher,
            paintResolver,
            widgets,
            db,
            TimeProvider.System,
            registry,
            new ChatHintService(db)
        );

        // A leading "!" no longer marks a command once the channel has moved to a custom prefix — the
        // bug this test guards: IsCommand was hardcoded false, then a channel-blind literal "!" check.
        await handler.HandleAsync(Event(channel, "!raid"));
        await handler.HandleAsync(Event(channel, "?raid"));

        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto => !dto.IsCommand && dto.Message == "!raid"),
                Arg.Any<CancellationToken>()
            );
        await notifier
            .Received(1)
            .SendChatMessageAsync(
                channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto => dto.IsCommand && dto.Message == "?raid"),
                Arg.Any<CancellationToken>()
            );
    }

    private static ChatMessageReceivedEvent Event(
        Guid channel,
        string message = "hello",
        string messageId = "m1",
        string userId = "u1",
        string? parentMessageId = null,
        string? rootMessageId = null,
        string messageType = "text",
        string? animationId = null
    ) =>
        new()
        {
            BroadcasterId = channel,
            MessageId = messageId,
            TwitchBroadcasterId = "123",
            UserId = userId,
            UserDisplayName = "Stoney",
            UserLogin = "stoney_eagle",
            Message = message,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
            ReplyParentMessageId = parentMessageId,
            ReplyThreadParentMessageId = rootMessageId,
            MessageType = messageType,
            AnimationId = animationId,
        };
}
