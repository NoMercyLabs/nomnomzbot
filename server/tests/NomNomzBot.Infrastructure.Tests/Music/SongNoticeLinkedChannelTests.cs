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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;
using RequestRecord = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// A streamer on Twitch, Kick and YouTube has one song queue. A notice about a request is said once, in the
/// chat the request came from, through the real chat router and its rules for where the bot may speak.
/// </summary>
public sealed class SongNoticeLinkedChannelTests : IDisposable
{
    private const string TrackUri = "https://www.youtube.com/watch?v=abc";
    private const string Title = "Song Q";

    private readonly LinkedChannelsDatabase _database = new();
    private readonly AppDbContext _db;
    private readonly SongRequestQueueStore _queue = new();
    private readonly IPlaybackStateReader _playbackState = Substitute.For<IPlaybackStateReader>();
    private readonly List<(string Platform, Guid ChannelId, string Line)> _sent = [];
    private readonly MusicChat _chat;
    private readonly SongRequestChat _requestChat;

    public SongNoticeLinkedChannelTests()
    {
        _database.AddKick();
        _db = _database.NewContext();
        Channel main = _db.Channels.Single(channel => channel.Id == LinkedChannelsDatabase.Twitch);
        main.BotChoice = AuthEnums.BotChoice.Shared;
        _db.SaveChanges();
        _playbackState.StateOf(Arg.Any<Guid>()).Returns(PlaybackState.Idle);
        _chat = TestMusicChat.Over(
            new ChatPlatformRouter(
                [
                    Platform(AuthEnums.Platform.Twitch),
                    Platform(AuthEnums.Platform.Kick),
                    Platform(AuthEnums.Platform.YouTube),
                ],
                _db,
                new OutboundChatShaper(),
                new TokenBucketChatSendQueue(),
                [],
                NullLogger<ChatPlatformRouter>.Instance
            )
        );
        _requestChat = new(
            _db,
            _queue,
            _playbackState,
            new MusicHistoryReader(_db),
            TimeProvider.System
        );
    }

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    public static TheoryData<string, Guid> PlatformAndItsChannel =>
        new()
        {
            { AuthEnums.Platform.Twitch, LinkedChannelsDatabase.Twitch },
            { AuthEnums.Platform.Kick, LinkedChannelsDatabase.Kick },
            { AuthEnums.Platform.YouTube, LinkedChannelsDatabase.YouTube },
        };

    [Theory]
    [MemberData(nameof(PlatformAndItsChannel))]
    public async Task A_failed_song_is_told_in_the_chat_of_the_request(
        string platform,
        Guid channelId
    )
    {
        _queue.SetInFlight(LinkedChannelsDatabase.Twitch.ToString(), RequestFrom(platform));

        await new SongPlaybackFailedChatNotice(
            _chat,
            _requestChat,
            _queue,
            _playbackState
        ).HandleAsync(Failed());

        AssertSaidOnceIn(platform, channelId, "@Bamo \"Song Q\" could not be played");
    }

    [Theory]
    [MemberData(nameof(PlatformAndItsChannel))]
    public async Task A_passed_over_song_is_told_in_the_chat_of_the_request(
        string platform,
        Guid channelId
    )
    {
        Waits(RequestFrom(platform));

        await new SongRequestPassedOverChatNotice(_chat, _requestChat).HandleAsync(PassedOver());

        AssertSaidOnceIn(platform, channelId, "\"Song Q\" is waiting for the Music Player page");
    }

    [Theory]
    [MemberData(nameof(PlatformAndItsChannel))]
    public async Task A_song_lost_at_the_player_is_told_in_the_chat_of_the_request(
        string platform,
        Guid channelId
    )
    {
        Waits(RequestFrom(platform));

        await new SongRequestLostAtProviderChatNotice(_chat, _requestChat).HandleAsync(
            new SongRequestLostAtProviderEvent
            {
                BroadcasterId = LinkedChannelsDatabase.Twitch,
                TrackUri = TrackUri,
                TrackName = Title,
                RequestedBy = "Bamo",
            }
        );

        AssertSaidOnceIn(
            platform,
            channelId,
            "@Bamo \"Song Q\" is no longer in the player's queue"
        );
    }

    [Fact]
    public async Task After_a_restart_the_stored_request_names_the_chat()
    {
        Waits(RequestFrom(platform: null));
        _db.Records.Add(
            new RequestRecord
            {
                BroadcasterId = LinkedChannelsDatabase.Twitch,
                Provider = AuthEnums.Platform.Kick,
                UserId = "4242",
                RecordType = SongRequestHistory.PendingRecordType,
                CreatedAt = DateTime.UtcNow.AddMinutes(-5),
                Data = JsonSerializer.Serialize(
                    new SongRequestHistory(TrackUri, Title, "Artist", null, "youtube"),
                    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
                ),
            }
        );
        await _db.SaveChangesAsync();

        await new SongRequestPassedOverChatNotice(_chat, _requestChat).HandleAsync(PassedOver());

        AssertSaidOnceIn(AuthEnums.Platform.Kick, LinkedChannelsDatabase.Kick, "\"Song Q\"");
    }

    [Fact]
    public async Task A_request_from_an_unknown_platform_is_told_in_the_main_chat()
    {
        Waits(RequestFrom(platform: null));

        await new SongRequestPassedOverChatNotice(_chat, _requestChat).HandleAsync(PassedOver());

        AssertSaidOnceIn(AuthEnums.Platform.Twitch, LinkedChannelsDatabase.Twitch, "\"Song Q\"");
    }

    [Fact]
    public async Task A_request_from_a_platform_without_a_channel_is_told_in_the_main_chat()
    {
        await _db
            .Channels.Where(channel => channel.Id == LinkedChannelsDatabase.Kick)
            .ExecuteDeleteAsync();
        Waits(RequestFrom(AuthEnums.Platform.Kick));

        await new SongRequestPassedOverChatNotice(_chat, _requestChat).HandleAsync(PassedOver());

        AssertSaidOnceIn(AuthEnums.Platform.Twitch, LinkedChannelsDatabase.Twitch, "\"Song Q\"");
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task A_linked_chat_where_the_bot_may_not_speak_gets_no_line_and_neither_does_the_main_chat(
        bool enabled,
        bool onboarded
    )
    {
        Channel kick = await _db.Channels.SingleAsync(channel =>
            channel.Id == LinkedChannelsDatabase.Kick
        );
        kick.Enabled = enabled;
        kick.IsOnboarded = onboarded;
        await _db.SaveChangesAsync();
        _queue.SetInFlight(
            LinkedChannelsDatabase.Twitch.ToString(),
            RequestFrom(AuthEnums.Platform.Kick)
        );

        await new SongPlaybackFailedChatNotice(
            _chat,
            _requestChat,
            _queue,
            _playbackState
        ).HandleAsync(Failed());

        _sent.Should().BeEmpty();
    }

    private void AssertSaidOnceIn(string platform, Guid channelId, string words)
    {
        (string Platform, Guid ChannelId, string Line) said = _sent
            .Should()
            .ContainSingle()
            .Subject;
        said.Platform.Should().Be(platform);
        said.ChannelId.Should().Be(channelId);
        said.Line.Should().Contain(words);
    }

    private void Waits(SongRequestEntry request) =>
        _queue
            .GetOrCreate(LinkedChannelsDatabase.Twitch.ToString())
            .Enqueue(request.OwnerKey, request);

    private static SongRequestEntry RequestFrom(string? platform) =>
        new(
            TrackUri,
            Title,
            "Artist",
            ImageUrl: null,
            DurationMs: 180_000,
            RequestedBy: "Bamo",
            Cost: 0,
            RequesterUserId: null,
            Code: "K7QM",
            RequesterPlatform: platform
        );

    private static SongPlaybackFailedEvent Failed() =>
        new()
        {
            BroadcasterId = LinkedChannelsDatabase.Twitch,
            TrackUri = TrackUri,
            TrackName = Title,
        };

    private static SongRequestPassedOverEvent PassedOver() =>
        new()
        {
            BroadcasterId = LinkedChannelsDatabase.Twitch,
            TrackUri = TrackUri,
            TrackName = Title,
        };

    private IChatPlatform Platform(string provider)
    {
        IChatPlatform platform = Substitute.For<IChatPlatform>();
        platform.Provider.Returns(provider);
        platform
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(true)
            .AndDoes(call => _sent.Add((provider, call.ArgAt<Guid>(0), call.ArgAt<string>(1))));
        return platform;
    }
}
