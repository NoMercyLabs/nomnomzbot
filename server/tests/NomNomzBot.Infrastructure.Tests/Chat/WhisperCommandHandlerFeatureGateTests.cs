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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Chat.Whispers;
using NomNomzBot.Infrastructure.Tests.Commands;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>A whispered built-in whose feature area is inactive is neither run nor answered.</summary>
public sealed class WhisperCommandHandlerFeatureGateTests
{
    private static readonly Guid StoneyId = Guid.Parse("0199c000-0000-7000-8000-0000000000b1");
    private const string BotId = "999";

    [Fact]
    public async Task A_whispered_queue_with_song_requests_off_is_not_run_and_not_answered()
    {
        MusicChannelFixture music = new(songRequestsOn: false, provider: "spotify");
        (WhisperCommandHandler handler, ITwitchWhispersApi whispers, IBuiltinCommand queue) = Build(
            music
        );

        await handler.HandleAsync(Whisper("!queue"));

        await queue.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
        await whispers
            .DidNotReceiveWithAnyArgs()
            .SendAsBotAsync(default, default!, default!, default!);
    }

    [Fact]
    public async Task A_whispered_queue_with_song_requests_on_is_answered()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: "spotify");
        (WhisperCommandHandler handler, ITwitchWhispersApi whispers, _) = Build(music);

        await handler.HandleAsync(Whisper("!queue"));

        await whispers.Received(1).SendAsBotAsync(StoneyId, BotId, "42", "Queue: Song A");
    }

    [Fact]
    public async Task A_whispered_command_the_channel_switched_off_is_not_run_and_not_answered()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: "spotify");
        (WhisperCommandHandler handler, ITwitchWhispersApi whispers, IBuiltinCommand queue) = Build(
            music,
            channel => channel.DisabledBuiltins["queue"] = 0
        );

        await handler.HandleAsync(Whisper("!queue"));

        await queue.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
        await whispers
            .DidNotReceiveWithAnyArgs()
            .SendAsBotAsync(default, default!, default!, default!);
    }

    [Fact]
    public async Task A_whispered_command_the_channel_keeps_for_a_role_is_not_run_and_points_to_chat()
    {
        MusicChannelFixture music = new(songRequestsOn: true, provider: "spotify");
        (WhisperCommandHandler handler, ITwitchWhispersApi whispers, IBuiltinCommand queue) = Build(
            music,
            channel => channel.BuiltinMinPermissionOverrides["queue"] = 10
        );

        await handler.HandleAsync(Whisper("!queue stoney_eagle"));

        await queue.DidNotReceiveWithAnyArgs().ExecuteAsync(default!);
        await whispers
            .Received(1)
            .SendAsBotAsync(StoneyId, BotId, "42", "!queue works in chat only.");
    }

    private static (
        WhisperCommandHandler Handler,
        ITwitchWhispersApi Whispers,
        IBuiltinCommand Queue
    ) Build(MusicChannelFixture music, Action<ChannelContext>? configure = null)
    {
        IBuiltinCommand queue = Substitute.For<IBuiltinCommand>();
        queue.BuiltinKey.Returns("queue");
        queue.FeatureArea.Returns(BuiltinFeatureAreas.SongRequests);
        queue.WhisperSafe.Returns(true);
        queue.DefaultMinPermissionLevel.Returns(0);
        queue.ExecuteAsync(default!).ReturnsForAnyArgs(Result.Success("Queue: Song A"));

        IBuiltinCommandCatalog catalog = Substitute.For<IBuiltinCommandCatalog>();
        catalog.Get("queue").Returns(queue);

        ChannelContext channel = new()
        {
            BroadcasterId = StoneyId,
            TwitchChannelId = StoneyId.ToString(),
            ChannelName = "stoney_eagle",
        };
        channel.SessionChatters["42"] = new("twitch", "42");
        configure?.Invoke(channel);
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.GetAll().Returns([channel]);

        ITwitchWhispersApi whispers = Substitute.For<ITwitchWhispersApi>();
        whispers
            .SendAsBotAsync(default, default!, default!, default!)
            .ReturnsForAnyArgs(Result.Success());
        IChatProvider chat = Substitute.For<IChatProvider>();
        IOutboundSanctionAccessor sanctions = Substitute.For<IOutboundSanctionAccessor>();
        sanctions.Begin(default!).ReturnsForAnyArgs(Substitute.For<IDisposable>());

        WhisperCommandHandler handler = new(
            catalog,
            registry,
            whispers,
            chat,
            sanctions,
            new WhisperRecipientCap(new FakeTimeProvider()),
            Substitute.For<IViewerTextSpamGate>(),
            NullLogger<WhisperCommandHandler>.Instance,
            music.Gate
        );
        return (handler, whispers, queue);
    }

    private static WhisperReceivedEvent Whisper(string text) =>
        new()
        {
            BroadcasterId = Guid.Empty,
            WhisperId = "w1",
            FromUserId = "42",
            FromUserDisplayName = "Viewer",
            FromUserLogin = "viewer",
            ToUserId = BotId,
            Text = text,
        };
}
