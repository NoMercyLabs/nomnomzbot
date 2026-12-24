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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.RateLimiting;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// A chat command's outcome reaches the dashboard tied to the message that asked for it: the song request
/// command names the track it queued and its place, or the music service's refusal code.
/// </summary>
public sealed class ChatCommandOutcomeTests
{
    private static readonly Guid Broadcaster = Guid.Parse("0198a000-0000-7000-8000-00000000c909");
    private const string AskingMessageId = "msg-sr-1";

    [Fact]
    public async Task A_queued_song_request_publishes_the_track_and_its_place_on_the_asking_message()
    {
        IMusicService music = Substitute.For<IMusicService>();
        MusicTrack track = new(
            "spotify:track:abc",
            "Daylight",
            "Kodaline",
            null,
            "https://i.scdn.co/image/abc",
            200_000,
            "spotify"
        );
        music
            .RequestTrackAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(Result.Success(track));
        music
            .GetQueueAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    null,
                    [
                        new("Other song", "Someone", null, 1000, "someone"),
                        new("Daylight", "Kodaline", null, 200_000, "Moeh", TrackUri: track.Uri),
                    ]
                )
            );

        CommandExecutedEvent run = await RunSongRequestAsync(music, "daylight kodaline");

        run.MessageId.Should().Be(AskingMessageId);
        run.Arguments.Should().Be("daylight kodaline");
        run.Outcome.Effects.Should().Equal(CommandEffects.SongRequest);
        run.Outcome.SongRequest.Should()
            .Be(
                new SongRequestOutcome(
                    true,
                    null,
                    "Daylight",
                    "Kodaline",
                    "spotify",
                    2,
                    "https://open.spotify.com/track/abc",
                    "https://i.scdn.co/image/abc"
                )
            );
    }

    [Fact]
    public async Task A_refused_song_request_publishes_the_refusal_code_and_no_track()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .RequestTrackAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(Result.Failure<MusicTrack>("The queue is full.", "QUEUE_FULL"));

        BotMessageTagLedger tags = new(TimeProvider.System);

        CommandExecutedEvent run = await RunSongRequestAsync(music, "daylight", tags);

        // Stoney, 2026-12-24: "music requests are not need to know".
        tags.Find(Broadcaster, BotEmittedLine.Stamp("queue is full"))
            .Should()
            .Be(new BotMessageTag(BotReplyKinds.Fun, AskingMessageId));
        run.MessageId.Should().Be(AskingMessageId);
        run.Outcome.SongRequest.Should()
            .Be(new SongRequestOutcome(false, "QUEUE_FULL", null, null, null, null, null, null));
    }

    private static async Task<CommandExecutedEvent> RunSongRequestAsync(
        IMusicService music,
        string query,
        IBotMessageTagLedger? tags = null
    )
    {
        CapturingEventBus bus = new();
        SongRequestBuiltin songRequest = new(music, TestBuiltinComposer.Create(), bus);
        IBuiltinCommandCatalog builtins = Substitute.For<IBuiltinCommandCatalog>();
        builtins.Get(songRequest.BuiltinKey).Returns(songRequest);

        ChannelContext channel = new()
        {
            BroadcasterId = Broadcaster,
            TwitchChannelId = "tw-909",
            ChannelName = "stoney_eagle",
        };
        IChannelRegistry registry = Substitute.For<IChannelRegistry>();
        registry.Get(Broadcaster).Returns(channel);

        ChatMessageHandler handler = new(
            registry,
            Substitute.For<IServiceScopeFactory>(),
            Substitute.For<ICooldownManager>(),
            TestReplyDispatcher.Over(AcceptingChat(), tags: tags),
            Substitute.For<IPipelineEngine>(),
            builtins,
            Substitute.For<ITemplateResolver>(),
            bus,
            new(),
            TimeProvider.System,
            new OutboundSanctionAccessor(),
            TestBuiltinComposer.Create(),
            NullLogger<ChatMessageHandler>.Instance
        );

        await handler.HandleAsync(
            new ChatMessageReceivedEvent
            {
                BroadcasterId = Broadcaster,
                MessageId = AskingMessageId,
                TwitchBroadcasterId = "tw-909",
                UserId = "tw-moeh",
                UserDisplayName = "Moeh",
                UserLogin = "moeh",
                Message = $"!{songRequest.BuiltinKey} {query}",
                Fragments = [],
                Badges = [],
                IsSubscriber = false,
                IsVip = false,
                IsModerator = false,
                IsBroadcaster = false,
            },
            CancellationToken.None
        );

        return bus.EventsOf<CommandExecutedEvent>().Single();
    }

    private static IInboundOriginChatSender AcceptingChat()
    {
        IInboundOriginChatSender chat = Substitute.For<IInboundOriginChatSender>();
        chat.SendReplyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        return chat;
    }
}
