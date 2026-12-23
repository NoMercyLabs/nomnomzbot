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
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Proves <see cref="DashboardHub.SendChatMessage"/> enforces the same two gates as the REST send path
/// (ChatController POST messages): Gate 1 entry (<see cref="IChannelAccessService"/>) and Gate 2
/// <c>chat:send</c> (Moderator floor) — a hub cannot carry <c>[RequireAction]</c>, so the gates run in the
/// method body. Denied callers get a failure response and the bot NEVER sends; allowed moderators send.
/// Also proves <see cref="DashboardHub.TriggerAction"/> no longer lies: it reports failure, not fake success.
/// Finally proves the multi-channel watch contract (<see cref="DashboardHub.JoinChannel"/> /
/// <see cref="DashboardHub.LeaveChannel"/> / <see cref="DashboardHub.OnDisconnectedAsync"/>): a single
/// connection may watch many channels at once, leaving one keeps the rest, and disconnect drops every watched
/// group — the set-based tracking a moderator monitoring several channels depends on.
/// </summary>
public sealed class DashboardHubAuthorizationTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000f11");
    private static readonly Guid Channel2 = Guid.Parse("0192a000-0000-7000-8000-000000000f13");
    private static readonly Guid Caller = Guid.Parse("0192a000-0000-7000-8000-000000000f12");

    private sealed record Fixture(
        DashboardHub Hub,
        IChatProvider Chat,
        IOperatorChatSender OperatorSender,
        IActionAuthorizationService Gate2,
        IGroupManager Groups,
        IChannelAccessService Access
    );

    private static Fixture Build(
        bool entryAllowed,
        bool gate2Allows,
        bool authenticated = true,
        string connectionId = "test-connection",
        bool botAllowed = false
    )
    {
        IChatSenderPolicy senderPolicy = Substitute.For<IChatSenderPolicy>();
        senderPolicy
            .CanSendAsBotAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(
                botAllowed switch
                {
                    true => Result.Success(),
                    false => Result.Failure(
                        "Only the broadcaster can send as the bot.",
                        "bot_sender_not_allowed"
                    ),
                }
            );
        IChatProvider chat = Substitute.For<IChatProvider>();
        chat.SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true);
        IChannelAccessService access = Substitute.For<IChannelAccessService>();
        access
            .CanResolveTenantAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(entryAllowed);

        IActionAuthorizationService gate2 = Substitute.For<IActionAuthorizationService>();
        gate2
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(gate2Allows));

        IOperatorChatSender operatorSender = Substitute.For<IOperatorChatSender>();
        operatorSender
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("tw-msg-1"));

        HubCallerContext context = Substitute.For<HubCallerContext>();
        context.UserIdentifier.Returns(authenticated ? Caller.ToString() : null);
        context.ConnectionId.Returns(connectionId);

        IGroupManager groups = Substitute.For<IGroupManager>();

        DashboardHub hub = new(
            Substitute.For<IChannelRegistry>(),
            NullLogger<DashboardHub>.Instance,
            chat,
            access,
            gate2,
            operatorSender,
            Substitute.For<IExternalChatRelay>(),
            senderPolicy,
            new()
        )
        {
            Context = context,
            Groups = groups,
        };
        return new(hub, chat, operatorSender, gate2, groups, access);
    }

    [Fact]
    public async Task SendTwitchChatMessage_sends_to_an_off_bot_channel_as_the_caller_never_the_bot()
    {
        Fixture f = Build(entryAllowed: false, gate2Allows: false);
        f.OperatorSender.SendToTwitchChannelAsync(
                Caller,
                "9001",
                "hi there",
                "reply-1",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success("tw-msg-2"));

        TwitchChatSendResponse response = await f.Hub.SendTwitchChatMessage(
            "9001",
            "hi there",
            "reply-1"
        );

        response.Success.Should().BeTrue();
        response.ErrorCode.Should().BeNull();
        response.MissingScope.Should().BeNull();
        await f
            .OperatorSender.Received(1)
            .SendToTwitchChannelAsync(
                Caller,
                "9001",
                "hi there",
                "reply-1",
                Arg.Any<CancellationToken>()
            );
        await f
            .Chat.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendTwitchChatMessage_reports_the_missing_scope_error_from_the_sender()
    {
        Fixture f = Build(entryAllowed: false, gate2Allows: false);
        f.OperatorSender.SendToTwitchChannelAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<string>("Missing required scope 'user:write:chat'.", "missing_scope")
            );

        TwitchChatSendResponse response = await f.Hub.SendTwitchChatMessage("9001", "hi", null);

        response.Success.Should().BeFalse();
        response.Error.Should().Contain("user:write:chat");
        response.ErrorCode.Should().Be("missing_scope");
        response.MissingScope.Should().Be("user:write:chat");
    }

    [Theory]
    [InlineData("abc", "hi")]
    [InlineData("", "hi")]
    [InlineData("9001", "  ")]
    public async Task SendTwitchChatMessage_rejects_a_bad_channel_or_empty_message_without_sending(
        string twitchId,
        string message
    )
    {
        Fixture f = Build(entryAllowed: false, gate2Allows: false);

        TwitchChatSendResponse response = await f.Hub.SendTwitchChatMessage(
            twitchId,
            message,
            null
        );

        response.Success.Should().BeFalse();
        await f
            .OperatorSender.DidNotReceive()
            .SendToTwitchChannelAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendChatMessage_from_a_caller_below_the_chat_send_floor_fails_and_never_sends()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: false);

        SendMessageResponse response = await f.Hub.SendChatMessage(Channel.ToString(), "hi chat");

        response.Success.Should().BeFalse();
        response.Error.Should().Be("Access denied");
        await f
            .Chat.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await f
            .OperatorSender.DidNotReceive()
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendChatMessage_denied_at_entry_fails_and_never_consults_gate2()
    {
        Fixture f = Build(entryAllowed: false, gate2Allows: true);

        SendMessageResponse response = await f.Hub.SendChatMessage(Channel.ToString(), "hi chat");

        response.Success.Should().BeFalse();
        await f
            .Gate2.DidNotReceive()
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
        await f
            .Chat.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendChatMessage_from_a_moderator_sends_through_the_chat_send_gate()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true);

        SendMessageResponse response = await f.Hub.SendChatMessage(Channel.ToString(), "hi chat");

        response.Success.Should().BeTrue();
        await f
            .Gate2.Received(1)
            .AuthorizeActionAsync(Caller, Channel, "chat:send", Arg.Any<CancellationToken>());
        // The default identity is the operator (their own account): the send rides the operator sender with the
        // caller's user id, never the bot provider (chat-client.md §3.1).
        await f
            .OperatorSender.Received(1)
            .SendAsUserAsync(Caller, Channel, "hi chat", null, Arg.Any<CancellationToken>());
        await f
            .Chat.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendChatMessage_as_bot_is_refused_when_the_policy_refuses_and_nothing_is_sent()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true, botAllowed: false);

        SendMessageResponse response = await f.Hub.SendChatMessage(
            Channel.ToString(),
            "hi chat",
            "bot"
        );

        response.Success.Should().BeFalse();
        response.Error.Should().Be("Only the broadcaster can send as the bot.");
        await f
            .Chat.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        // No silent fallback to "you": the operator sender is not called either.
        await f
            .OperatorSender.DidNotReceive()
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendChatMessage_as_bot_sends_as_the_bot_when_the_policy_allows()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true, botAllowed: true);

        SendMessageResponse response = await f.Hub.SendChatMessage(
            Channel.ToString(),
            "hi chat",
            "bot"
        );

        response.Success.Should().BeTrue();
        await f.Chat.Received(1).SendMessageAsync(Channel, "hi chat", Arg.Any<CancellationToken>());
        await f
            .OperatorSender.DidNotReceive()
            .SendAsUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendChatMessage_from_an_unauthenticated_connection_fails()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true, authenticated: false);

        SendMessageResponse response = await f.Hub.SendChatMessage(Channel.ToString(), "hi chat");

        response.Success.Should().BeFalse();
        await f
            .Chat.DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TriggerAction_reports_failure_instead_of_fake_success()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true);

        ActionResponse response = await f.Hub.TriggerAction(Channel.ToString(), "nuke", null);

        response.Success.Should().BeFalse("an unimplemented action must never claim it ran");
        response.Error.Should().NotBeNullOrEmpty();
    }

    // ── Multi-channel watch (a moderator monitoring several channels in one session) ──────────────

    [Fact]
    public async Task Joining_without_any_read_right_joins_only_the_base_group()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: false, connectionId: "conn-viewer");

        JoinChannelResponse response = await f.Hub.JoinChannel(Channel.ToString());

        response.Success.Should().BeTrue();
        response.GrantedClasses.Should().BeEmpty();
        await f
            .Groups.Received(1)
            .AddToGroupAsync("conn-viewer", $"channel-{Channel}", Arg.Any<CancellationToken>());
        await f
            .Groups.DidNotReceive()
            .AddToGroupAsync(
                "conn-viewer",
                Arg.Is<string>(g => g.StartsWith($"channel-{Channel}:")),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Joining_receives_only_the_classes_whose_read_right_the_caller_holds()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: false, connectionId: "conn-vip");
        f.Gate2.AuthorizeActionAsync(Caller, Channel, "chat:read", Arg.Any<CancellationToken>())
            .Returns(Result.Success(true));

        JoinChannelResponse response = await f.Hub.JoinChannel(Channel.ToString());

        response.GrantedClasses.Should().Equal("chat");
        await f
            .Groups.Received(1)
            .AddToGroupAsync("conn-vip", $"channel-{Channel}:chat", Arg.Any<CancellationToken>());
        await f
            .Groups.DidNotReceive()
            .AddToGroupAsync(
                "conn-vip",
                $"channel-{Channel}:moderation",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Joining_multiple_channels_adds_the_connection_to_every_channel_group()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true, connectionId: "conn-multi-join");

        JoinChannelResponse a = await f.Hub.JoinChannel(Channel.ToString());
        JoinChannelResponse b = await f.Hub.JoinChannel(Channel2.ToString());

        a.Success.Should().BeTrue();
        b.Success.Should().BeTrue();
        await f
            .Groups.Received(1)
            .AddToGroupAsync("conn-multi-join", $"channel-{Channel}", Arg.Any<CancellationToken>());
        await f
            .Groups.Received(1)
            .AddToGroupAsync(
                "conn-multi-join",
                $"channel-{Channel2}",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Disconnecting_removes_the_connection_from_every_watched_channel_group()
    {
        // The regression guard for set-based tracking: the old single-value map remembered only the LAST
        // channel joined, so a disconnect leaked every earlier channel's group. Now disconnect drops them all.
        Fixture f = Build(entryAllowed: true, gate2Allows: true, connectionId: "conn-multi-disc");
        await f.Hub.JoinChannel(Channel.ToString());
        await f.Hub.JoinChannel(Channel2.ToString());

        await f.Hub.OnDisconnectedAsync(null);

        await f
            .Groups.Received(1)
            .RemoveFromGroupAsync(
                "conn-multi-disc",
                $"channel-{Channel}",
                Arg.Any<CancellationToken>()
            );
        await f
            .Groups.Received(1)
            .RemoveFromGroupAsync(
                "conn-multi-disc",
                $"channel-{Channel2}",
                Arg.Any<CancellationToken>()
            );
    }

    // ── The Vue dashboard joins with the channel's public ULID, never the raw Guid ──────────────

    [Fact]
    public async Task Joining_with_the_ulid_form_adds_the_connection_to_the_dashed_guid_group()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true, connectionId: "conn-ulid");

        JoinChannelResponse response = await f.Hub.JoinChannel(GuidUlidCodec.Encode(Channel));

        response.Success.Should().BeTrue();
        await f
            .Access.Received(1)
            .CanResolveTenantAsync(
                Caller.ToString(),
                Channel.ToString(),
                Arg.Any<CancellationToken>()
            );
        await f
            .Groups.Received(1)
            .AddToGroupAsync("conn-ulid", $"channel-{Channel}", Arg.Any<CancellationToken>());
        await f
            .Groups.Received(1)
            .AddToGroupAsync("conn-ulid", $"channel-{Channel}:chat", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Joining_a_ulid_channel_the_caller_cannot_access_is_refused_and_adds_no_group()
    {
        Fixture f = Build(entryAllowed: false, gate2Allows: true, connectionId: "conn-ulid-no");

        JoinChannelResponse response = await f.Hub.JoinChannel(GuidUlidCodec.Encode(Channel));

        response.Success.Should().BeFalse();
        response.Error.Should().Be("Access denied");
        await f
            .Access.Received(1)
            .CanResolveTenantAsync(
                Caller.ToString(),
                Channel.ToString(),
                Arg.Any<CancellationToken>()
            );
        await f
            .Groups.DidNotReceive()
            .AddToGroupAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Leaving_with_the_ulid_form_removes_the_dashed_guid_groups()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true, connectionId: "conn-ulid-leave");
        await f.Hub.JoinChannel(GuidUlidCodec.Encode(Channel));

        await f.Hub.LeaveChannel(GuidUlidCodec.Encode(Channel));

        await f
            .Groups.Received(1)
            .RemoveFromGroupAsync(
                "conn-ulid-leave",
                $"channel-{Channel}",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Sending_chat_with_the_ulid_form_reaches_the_channel_gates_and_sends()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true);

        SendMessageResponse response = await f.Hub.SendChatMessage(
            GuidUlidCodec.Encode(Channel),
            "hi chat"
        );

        response.Success.Should().BeTrue();
        await f
            .OperatorSender.Received(1)
            .SendAsUserAsync(Caller, Channel, "hi chat", null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Leaving_one_channel_keeps_the_others_watched()
    {
        Fixture f = Build(entryAllowed: true, gate2Allows: true, connectionId: "conn-leave-one");
        await f.Hub.JoinChannel(Channel.ToString());
        await f.Hub.JoinChannel(Channel2.ToString());

        await f.Hub.LeaveChannel(Channel.ToString());
        f.Groups.ClearReceivedCalls();

        // Channel2 is still watched: a later disconnect drops exactly it, and never re-touches the left channel.
        await f.Hub.OnDisconnectedAsync(null);
        await f
            .Groups.Received(1)
            .RemoveFromGroupAsync(
                "conn-leave-one",
                $"channel-{Channel2}",
                Arg.Any<CancellationToken>()
            );
        await f
            .Groups.DidNotReceive()
            .RemoveFromGroupAsync(
                "conn-leave-one",
                $"channel-{Channel}",
                Arg.Any<CancellationToken>()
            );
    }
}
