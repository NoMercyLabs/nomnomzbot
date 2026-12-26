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

using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Platform.Eventing.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Platform.Eventing.EventHandlers;

/// <summary>
/// The chat of a channel is read by the account that may read it there, so it moves when an own bot comes
/// or goes. The shared bot's own sign-in belongs to no channel and moves nothing.
/// </summary>
public sealed class ChatReaderOnOwnBotChangeHandlerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000d183");

    private readonly ITwitchEventSubService _eventSub = Substitute.For<ITwitchEventSubService>();

    public ChatReaderOnOwnBotChangeHandlerTests() =>
        _eventSub
            .EnsureSubscribedAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyCollection<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

    [Fact]
    public async Task The_chat_reading_moves_when_an_own_bot_is_connected()
    {
        await Handler().HandleAsync(Connected(Channel));

        await ChatReadMovedAsync(times: 1);
    }

    [Fact]
    public async Task The_chat_reading_moves_when_an_own_bot_is_gone()
    {
        await Handler()
            .HandleAsync(
                new BotAccountDisconnectedEvent
                {
                    BroadcasterId = Channel,
                    BotAccountId = Guid.NewGuid(),
                    Reason = "channel_bot_disconnect",
                }
            );

        await ChatReadMovedAsync(times: 1);
    }

    [Fact]
    public async Task The_shared_bot_signing_in_moves_no_channel()
    {
        await Handler().HandleAsync(Connected(Guid.Empty));

        await _eventSub
            .DidNotReceiveWithAnyArgs()
            .EnsureSubscribedAsync(default, default!, Arg.Any<CancellationToken>());
    }

    private ChatReaderOnOwnBotChangeHandler Handler() =>
        new(new(_eventSub, NullLogger<ChannelChatReader>.Instance));

    private static BotAccountAuthorizedEvent Connected(Guid channel) =>
        new()
        {
            BroadcasterId = channel,
            BotAccountId = Guid.NewGuid(),
            IdentityType = "custom",
            BotUsername = "own_bot",
        };

    private Task ChatReadMovedAsync(int times) =>
        _eventSub
            .Received(times)
            .EnsureSubscribedAsync(
                Channel,
                Arg.Is<IReadOnlyCollection<string>>(types =>
                    types.Contains("channel.chat.message")
                ),
                Arg.Any<CancellationToken>()
            );
}
