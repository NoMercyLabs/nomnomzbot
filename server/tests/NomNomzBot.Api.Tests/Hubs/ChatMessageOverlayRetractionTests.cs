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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves a chat line removed before its overlay push never reaches the overlay or a widget route, while the
/// dashboard (moderators) still gets it, and an untouched line still goes everywhere with its ids.
/// </summary>
public sealed class ChatMessageOverlayRetractionTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000c1");

    private sealed record Rig(
        ChatMessageBroadcastHandler Handler,
        IDashboardNotifier Notifier,
        IWidgetNotifier Widgets,
        RetractedChatRegistry Registry
    );

    private static Rig Build(WidgetTestDbContext db)
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        IChatMessageDecorator decorator = Substitute.For<IChatMessageDecorator>();
        decorator
            .DecorateAsync(Arg.Any<ChatMessageReceivedEvent>(), Arg.Any<CancellationToken>())
            .Returns(new DecoratedChatMessage { Fragments = [] });
        RetractedChatRegistry registry = new(TimeProvider.System);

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
            retracted: registry
        );
        return new(handler, notifier, widgets, registry);
    }

    private static ChatMessageReceivedEvent Line(string messageId, string userId) =>
        new()
        {
            BroadcasterId = Channel,
            MessageId = messageId,
            TwitchBroadcasterId = "123",
            UserId = userId,
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = "Best viewers with streamboo .com",
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };

    [Fact]
    public async Task A_line_whose_message_id_was_removed_never_reaches_the_overlay_but_reaches_the_dashboard()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Rig rig = Build(db);
        ChatMessageReceivedEvent line = Line("spam-msg-1", "spammer-1");
        rig.Registry.RetractMessage(Channel, "spam-msg-1");

        await rig.Handler.HandleAsync(line);

        await rig
            .Notifier.Received(1)
            .SendChatMessageAsync(
                Channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto =>
                    dto.Id == "spam-msg-1" && dto.UserId == "spammer-1"
                ),
                Arg.Any<CancellationToken>()
            );
        rig.Widgets.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_line_from_a_chatter_banned_earlier_never_reaches_the_overlay_but_reaches_the_dashboard()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Rig rig = Build(db);
        ChatMessageReceivedEvent line = Line("spam-msg-2", "spammer-2");
        rig.Registry.RetractUser(Channel, "twitch", "spammer-2");

        await rig.Handler.HandleAsync(line);

        await rig
            .Notifier.Received(1)
            .SendChatMessageAsync(
                Channel.ToString(),
                Arg.Is<DashboardChatMessageDto>(dto => dto.Id == "spam-msg-2"),
                Arg.Any<CancellationToken>()
            );
        rig.Widgets.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_line_before_a_chat_clear_never_reaches_the_overlay()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Rig rig = Build(db);
        ChatMessageReceivedEvent line = Line("old-msg", "viewer-3");
        rig.Registry.RetractAll(Channel);

        await rig.Handler.HandleAsync(line);

        rig.Widgets.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task An_untouched_line_still_goes_to_the_overlay_with_its_message_and_user_id()
    {
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Rig rig = Build(db);
        rig.Registry.RetractMessage(Channel, "some-other-msg");
        rig.Registry.RetractUser(Channel, "twitch", "some-other-user");
        rig.Registry.RetractUser(Channel, "kick", "fine-user");

        await rig.Handler.HandleAsync(Line("fine-msg", "fine-user"));

        await rig
            .Widgets.Received(1)
            .BroadcastOverlayEventAsync(
                Channel.ToString(),
                Arg.Is<OverlayEventDto>(overlay => IsChatLine(overlay, "fine-msg", "fine-user")),
                Arg.Any<CancellationToken>()
            );
    }

    private static bool IsChatLine(OverlayEventDto overlay, string messageId, string userId)
    {
        using JsonDocument payload = JsonDocument.Parse(overlay.Payload);
        JsonElement root = payload.RootElement;
        return overlay.Type == "ChatMessage"
            && root.GetProperty("id").GetString() == messageId
            && root.GetProperty("userId").GetString() == userId;
    }
}
