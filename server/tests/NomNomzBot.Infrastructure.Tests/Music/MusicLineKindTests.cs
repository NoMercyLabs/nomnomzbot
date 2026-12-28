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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.PipelineActions;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Every line a music step or a music notice sends is a fun reply, so it is hidden with the other fun and
/// music bot replies, and the words chat sees stay the same.
/// </summary>
public sealed class MusicLineKindTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-0000000d0c85");

    private readonly BotMessageTagLedger _ledger = new(TimeProvider.System);
    private readonly IChatProvider _chat = Substitute.For<IChatProvider>();
    private readonly List<string> _sent = [];
    private readonly ServiceCollection _services = new();

    public MusicLineKindTests()
    {
        _chat
            .SendMessageAsync(Channel, Arg.Do<string>(_sent.Add), Arg.Any<CancellationToken>())
            .Returns(true);
        _chat
            .SendReplyAsync(
                Channel,
                Arg.Any<string>(),
                Arg.Do<string>(_sent.Add),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        _services.AddSingleton(_chat);
        _services.AddSingleton<IBotMessageTagLedger>(_ledger);
        _services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        _services.AddSingleton(TestSongRequestChat.NothingKnown());
    }

    [Fact]
    public async Task A_channel_point_song_request_is_stored_as_a_fun_line()
    {
        SongRequestAction action = SongRequest();

        await action.ExecuteAsync(Context(messageId: "", redemptionId: "redeem-1"), Request());

        string line = _sent.Should().ContainSingle().Subject;
        line.Should().StartWith("@Bamo ").And.Contain("Song Q");
        AuthDbContext db = AuthTestBuilder.NewContext();
        await new ChatMessagePersistenceHandler(db, null, _ledger).HandleAsync(
            BotChatLineReceivedEvent.Of(Echo(line))
        );
        ChatMessage row = await db.ChatMessages.SingleAsync();
        row.BotReplyKind.Should().Be(BotReplyKinds.Fun);
        row.AnswersMessageId.Should().BeNull();
    }

    [Fact]
    public async Task A_song_request_asked_in_chat_names_the_asking_message()
    {
        SongRequestAction action = SongRequest();

        await action.ExecuteAsync(Context(messageId: "msg-sr-1", redemptionId: null), Request());

        _ledger
            .Find(Channel, _sent.Should().ContainSingle().Subject)
            .Should()
            .Be(new BotMessageTag(BotReplyKinds.Fun, "msg-sr-1"));
    }

    [Fact]
    public async Task A_refusal_threaded_under_the_asking_message_is_a_fun_line()
    {
        _services.AddSingleton(Substitute.For<IApplicationDbContext>());
        _services.AddSingleton(Composer());
        IMusicService music = Substitute.For<IMusicService>();
        music
            .GetQueueAsync(Channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, []));
        _services.AddSingleton(music);
        SongWrongAction action = FromContainer<SongWrongAction>();
        PipelineExecutionContext context = Context(messageId: "msg-wrong-1", redemptionId: null);
        context.Variables["args.1"] = "K7QM";

        await action.ExecuteAsync(context, new() { Type = "song_wrong" });

        _ledger
            .Find(Channel, _sent.Should().ContainSingle().Subject)
            .Should()
            .Be(new BotMessageTag(BotReplyKinds.Fun, "msg-wrong-1"));
    }

    [Fact]
    public async Task The_passed_over_notice_is_a_fun_line()
    {
        await FromContainer<SongRequestPassedOverChatNotice>()
            .HandleAsync(
                new SongRequestPassedOverEvent
                {
                    BroadcasterId = Channel,
                    TrackUri = "spotify:track:abc",
                    TrackName = "Song Q",
                }
            );

        AssertOneUnaskedFunLine();
    }

    [Fact]
    public async Task The_lost_at_the_player_notice_is_a_fun_line()
    {
        await FromContainer<SongRequestLostAtProviderChatNotice>()
            .HandleAsync(
                new SongRequestLostAtProviderEvent
                {
                    BroadcasterId = Channel,
                    TrackUri = "spotify:track:abc",
                    TrackName = "Song Q",
                    RequestedBy = "Bamo",
                }
            );

        AssertOneUnaskedFunLine();
    }

    [Fact]
    public async Task The_playback_failed_notice_is_a_fun_line()
    {
        _services.AddSingleton<ISongRequestQueueStore>(new SongRequestQueueStore());
        IPlaybackStateReader playbackState = Substitute.For<IPlaybackStateReader>();
        playbackState.StateOf(Channel).Returns(PlaybackState.Idle);
        _services.AddSingleton(playbackState);

        await FromContainer<SongPlaybackFailedChatNotice>()
            .HandleAsync(
                new SongPlaybackFailedEvent
                {
                    BroadcasterId = Channel,
                    TrackUri = "spotify:track:abc",
                    TrackName = "Song Q",
                }
            );

        AssertOneUnaskedFunLine();
    }

    private void AssertOneUnaskedFunLine() =>
        _ledger
            .Find(Channel, _sent.Should().ContainSingle().Subject)
            .Should()
            .Be(new BotMessageTag(BotReplyKinds.Fun, AnswersMessageId: null));

    private SongRequestAction SongRequest()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .RequestTrackAsync(
                Channel.ToString(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>(),
                Arg.Any<string>()
            )
            .Returns(
                Result.Success(
                    new MusicTrack(
                        "spotify:track:abc",
                        "Song Q",
                        "Artist",
                        null,
                        null,
                        0,
                        "spotify"
                    )
                )
            );
        music
            .GetQueueAsync(Channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(new MusicQueue(null, []));
        _services.AddSingleton(music);
        _services.AddSingleton(Composer());
        _services.AddSingleton(Substitute.For<IChannelRegistry>());
        return FromContainer<SongRequestAction>();
    }

    private static IBuiltinResponseComposer Composer() =>
        new BuiltinResponseComposer(
            TestTemplateResolver.Create(),
            NoPlatformBuiltinReplies.Instance,
            FakeChannelBuiltinReplies.None
        );

    // Builds the class as the container does: each music class it takes is registered as itself.
    private T FromContainer<T>()
        where T : class
    {
        foreach (
            Type dependency in typeof(T)
                .GetConstructors()[0]
                .GetParameters()
                .Select(parameter => parameter.ParameterType)
                .Where(type => type.IsClass && type.Namespace == typeof(MusicService).Namespace)
        )
            _services.TryAddSingleton(dependency);

        return ActivatorUtilities.CreateInstance<T>(_services.BuildServiceProvider());
    }

    private static PipelineExecutionContext Context(string messageId, string? redemptionId) =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "twitch-42",
            TriggeredByDisplayName = "Bamo",
            MessageId = messageId,
            RedemptionId = redemptionId,
            RawMessage = "lofi beats",
        };

    private static ActionDefinition Request() =>
        new()
        {
            Type = "song_request",
            Parameters = new Dictionary<string, JsonElement>
            {
                ["query"] = JsonSerializer.SerializeToElement("lofi beats"),
            },
        };

    private static ChatMessageReceivedEvent Echo(string text) =>
        new()
        {
            OccurredAt = DateTimeOffset.UtcNow,
            BroadcasterId = Channel,
            MessageId = "bot-echo-1",
            Provider = AuthEnums.Platform.Twitch,
            TwitchBroadcasterId = "998877",
            UserId = "bot-1",
            UserDisplayName = "Bot",
            UserLogin = "bot",
            Message = text,
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
            MessageType = "text",
        };
}
