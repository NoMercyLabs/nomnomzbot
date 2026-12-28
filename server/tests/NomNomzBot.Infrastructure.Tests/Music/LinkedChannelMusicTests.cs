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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Platform.RateLimiting;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Discord;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;
using ContractPlaylist = NomNomzBot.Application.Contracts.Music.MusicPlaylistDto;
using RequestRecord = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Music asked for in the YouTube chat reads and changes what the streamer has on the main channel: the queue,
/// the playlists, the history and the votes. The answer goes to the chat that asked, and a second streamer
/// keeps their own.
/// </summary>
public sealed partial class LinkedChannelMusicTests : IDisposable
{
    private const string TrackUri = "spotify:track:one";

    private readonly LinkedChannelsDatabase _database = new();
    private readonly MusicConfigDbFixture _config = new();
    private readonly IMusicService _music = Substitute.For<IMusicService>();
    private readonly IMusicProviderManageApi _manage = Substitute.For<IMusicProviderManageApi>();
    private readonly IChatProvider _chat = Substitute.For<IChatProvider>();
    private readonly IChannelRegistry _channels = Substitute.For<IChannelRegistry>();

    public LinkedChannelMusicTests()
    {
        _channels
            .Get(LinkedChannelsDatabase.YouTube)
            .Returns(LinkedChannelsDatabase.YouTubeInMemory());
        _music
            .GetActiveProviderKeyAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns("spotify");
        _music
            .GetNowPlayingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                new NowPlaying(
                    TrackName: "Song",
                    Artist: "Artist",
                    Album: null,
                    ImageUrl: null,
                    DurationMs: 180_000,
                    ProgressMs: 1_000,
                    IsPlaying: true,
                    Volume: 50,
                    RequestedBy: null,
                    Provider: "spotify",
                    TrackUri: TrackUri
                )
            );
        _music
            .SkipAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _music
            .AddToQueueAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(Result.Success());
        _manage
            .SaveTracksAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _manage
            .AddPlaylistTracksAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _manage
            .IsTrackInPlaylistAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(false));
        ListsPlaylist(LinkedChannelsDatabase.Twitch, "Main Mix");
        ListsPlaylist(LinkedChannelsDatabase.UnlinkedYouTube, "Own Mix");
    }

    public void Dispose()
    {
        _database.Dispose();
        _config.Dispose();
    }

    public static TheoryData<Guid, Guid> ChatAndMusicChannel =>
        new()
        {
            { LinkedChannelsDatabase.YouTube, LinkedChannelsDatabase.Twitch },
            { LinkedChannelsDatabase.UnlinkedYouTube, LinkedChannelsDatabase.UnlinkedYouTube },
        };

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task The_save_step_saves_in_the_account_of_the_main_channel(Guid chat, Guid owner)
    {
        IEventBus events = Substitute.For<IEventBus>();
        MusicSaveTrackAction action = new(
            _music,
            MusicWriteQueueTestKit.Over(_manage),
            events,
            _channels
        );

        ActionResult result = await action.ExecuteAsync(Run(chat), Step("music_save_track"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ChannelsAsked(_manage, nameof(IMusicProviderManageApi.SaveTracksAsync))
            .Should()
            .Equal(owner);
        events
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<TrackSavedChangedEvent>()
            .Should()
            .ContainSingle()
            .Which.BroadcasterId.Should()
            .Be(owner);
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task The_playlist_step_adds_on_the_main_channel_and_answers_the_asking_chat(
        Guid chat,
        Guid owner
    )
    {
        PlaylistAddAction action = new(
            _music,
            _manage,
            MusicWriteQueueTestKit.Over(_manage),
            TestMusicChat.Over(_chat),
            DiscordTemplateTestSupport.CreateResolver(),
            TestBuiltinComposer.Create(),
            _channels,
            NullLogger<PlaylistAddAction>.Instance
        );

        ActionResult result = await action.ExecuteAsync(
            Run(chat),
            Step("playlist_add", ("playlist_id", "pl1"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ChannelsAsked(_manage, nameof(IMusicProviderManageApi.IsTrackInPlaylistAsync))
            .Should()
            .Equal(owner);
        ChannelsAsked(_manage, nameof(IMusicProviderManageApi.AddPlaylistTracksAsync))
            .Should()
            .Equal(owner);
        _chat.ReceivedCalls().Select(call => (Guid)call.GetArguments()[0]!).Should().Equal(chat);
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task The_favorite_step_reads_the_history_of_the_main_channel(Guid chat, Guid owner)
    {
        await using AppDbContext db = _database.NewContext();
        AddRequest(db, LinkedChannelsDatabase.Twitch, "Main Favorite");
        AddRequest(db, LinkedChannelsDatabase.UnlinkedYouTube, "Own Favorite");
        await db.SaveChangesAsync();
        SongRequestFavoriteAction action = new(
            db,
            _music,
            NullLogger<SongRequestFavoriteAction>.Instance,
            _channels
        );
        PipelineExecutionContext run = Run(chat);

        ActionResult result = await action.ExecuteAsync(run, Step("song_request_favorite"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        run.Variables["music.favorite.track"]
            .Should()
            .Be(owner == LinkedChannelsDatabase.Twitch ? "Main Favorite" : "Own Favorite");
    }

    [Fact]
    public async Task Votes_from_both_chats_count_for_one_song_and_a_stranger_has_their_own_votes()
    {
        VoteSkipBuiltin sut = new(_music, TestBuiltinComposer.Create(), new VoteSkipTallies());

        Result<string> youTube = await sut.ExecuteAsync(
            Said(LinkedChannelsDatabase.YouTube, AuthEnums.Platform.YouTube, "u1")
        );
        // The same id on another platform is another person.
        Result<string> twitch = await sut.ExecuteAsync(
            Said(LinkedChannelsDatabase.Twitch, AuthEnums.Platform.Twitch, "u1")
        );
        Result<string> stranger = await sut.ExecuteAsync(
            Said(LinkedChannelsDatabase.UnlinkedYouTube, AuthEnums.Platform.YouTube, "u2")
        );

        youTube.Value.Should().Contain("1/3");
        twitch.Value.Should().Contain("2/3");
        stranger.Value.Should().Contain("1/3");
    }

    [Fact]
    public async Task A_skip_starts_the_moderator_cooldown_of_the_main_channel_for_every_chat()
    {
        SkipBuiltin sut = new(
            _music,
            TestBuiltinComposer.Create(),
            MusicGateTestKit.Gate(holdsGrant: false),
            new CooldownManager(TimeProvider.System)
        );

        await sut.ExecuteAsync(Moderator(LinkedChannelsDatabase.YouTube));
        await sut.ExecuteAsync(Moderator(LinkedChannelsDatabase.Twitch));
        await sut.ExecuteAsync(Moderator(LinkedChannelsDatabase.UnlinkedYouTube));

        _music
            .ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IMusicService.SkipAsync))
            .Select(call => (string)call.GetArguments()[0]!)
            .Should()
            .Equal(
                LinkedChannelsDatabase.YouTube.ToString(),
                LinkedChannelsDatabase.UnlinkedYouTube.ToString()
            );
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task Banger_adds_to_the_playlist_of_the_main_channel(Guid chat, Guid owner)
    {
        // The config service runs on the main channel by itself; here both ids hold the same choice.
        await _config.Service.UpdateConfigAsync(
            chat.ToString(),
            new UpdateMusicConfigDto
            {
                BangerPlaylistId = "pl1",
                BangerPlaylistProvider = "spotify",
            }
        );
        BangerBuiltin sut = new(
            _music,
            _manage,
            MusicWriteQueueTestKit.Over(_manage),
            _config.Service,
            TestBuiltinComposer.Create(),
            NullLogger<BangerBuiltin>.Instance
        );

        Result<string> reply = await sut.ExecuteAsync(Said(chat, AuthEnums.Platform.YouTube, "u1"));

        ChannelsAsked(_manage, nameof(IMusicProviderManageApi.AddPlaylistTracksAsync))
            .Should()
            .Equal(owner);
        reply
            .Value.Should()
            .Contain(owner == LinkedChannelsDatabase.Twitch ? "Main Mix" : "Own Mix");
    }

    private void ListsPlaylist(Guid channel, string name) =>
        _manage
            .ListPlaylistsAsync(channel, "spotify", Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<ContractPlaylist>>([
                    new ContractPlaylist("pl1", name, null, false, 1, null, "spotify"),
                ])
            );

    private static List<Guid> ChannelsAsked(IMusicProviderManageApi manage, string method) =>
        [
            .. manage
                .ReceivedCalls()
                .Where(call => call.GetMethodInfo().Name == method)
                .Select(call => (Guid)call.GetArguments()[0]!),
        ];

    private static void AddRequest(AppDbContext db, Guid channel, string name) =>
        db.Records.Add(
            new RequestRecord
            {
                BroadcasterId = channel,
                Provider = AuthEnums.Platform.YouTube,
                UserId = "UC-1",
                RecordType = SongRequestHistory.RecordType,
                Data = JsonSerializer.Serialize(
                    new SongRequestHistory(TrackUri, name, "Artist", null, "spotify"),
                    new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }
                ),
            }
        );

    private static PipelineExecutionContext Run(Guid channel) =>
        new()
        {
            BroadcasterId = channel,
            TriggeredByUserId = "UC-1",
            TriggeredByDisplayName = "Viewer",
            TriggeredByPlatform = AuthEnums.Platform.YouTube,
            MessageId = "message-1",
            RawMessage = "!go",
            CancellationToken = default,
        };

    // The running bot puts the main channel on the context of a command from a linked chat.
    private static BuiltinCommandContext Said(
        Guid channel,
        string platform,
        string userId,
        int roleLevel = 0
    ) =>
        new()
        {
            RoleLevel = roleLevel,
            BroadcasterId = channel,
            ConfigBroadcasterId =
                channel == LinkedChannelsDatabase.YouTube ? LinkedChannelsDatabase.Twitch : channel,
            TriggeringPlatform = platform,
            TriggeringUserId = userId,
            TriggeringUserDisplayName = userId,
            TriggeringUserLogin = userId,
            Args = string.Empty,
        };

    private static BuiltinCommandContext Moderator(Guid channel) =>
        Said(channel, AuthEnums.Platform.YouTube, "mod-1", roleLevel: 10);

    private static ActionDefinition Step(
        string type,
        params (string Name, string Value)[] fields
    ) =>
        new()
        {
            Type = type,
            Parameters = fields.ToDictionary(
                field => field.Name,
                field => JsonSerializer.SerializeToElement(field.Value)
            ),
        };
}
