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
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Music;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands.Builtins;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.PipelineActions;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Commands.Builtins;
using NomNomzBot.Infrastructure.Tests.Platform;
using NSubstitute;
using ContractPlaylist = NomNomzBot.Application.Contracts.Music.MusicPlaylistDto;
using RequestRecord = NomNomzBot.Domain.Platform.Entities.Record;

namespace NomNomzBot.Infrastructure.Tests.Music;

public sealed partial class LinkedChannelMusicTests
{
    public static TheoryData<string, Guid, Guid> AccountSteps
    {
        get
        {
            string[] steps =
            [
                "music_unsave_track",
                "music_toggle_saved",
                "music_remove_from_playlist",
                "music_follow_artist",
                "music_unfollow_artist",
            ];
            TheoryData<string, Guid, Guid> data = [];
            foreach (string step in steps)
            {
                data.Add(step, LinkedChannelsDatabase.YouTube, LinkedChannelsDatabase.Twitch);
                data.Add(
                    step,
                    LinkedChannelsDatabase.UnlinkedYouTube,
                    LinkedChannelsDatabase.UnlinkedYouTube
                );
            }
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AccountSteps))]
    public async Task A_step_on_the_music_account_changes_the_account_of_the_main_channel(
        string step,
        Guid chat,
        Guid owner
    )
    {
        Hearing(volume: 50, artistId: "artist-1");
        AccountWritesSucceed();
        ICommandAction action = AccountAction(step);

        ActionResult result = await action.ExecuteAsync(
            Run(chat),
            Step(step, ("playlistId", "pl1"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        ChannelsAsked(_manage, ExpectedWrite(step)).Should().Equal(owner);
        _manage
            .ReceivedCalls()
            .Select(call => (Guid)call.GetArguments()[0]!)
            .Distinct()
            .Should()
            .Equal(owner);
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task A_song_played_once_is_resumed_on_the_main_channel(Guid chat, Guid owner)
    {
        PlayOnceResumeTracker tracker = new();
        _music
            .PlayTrackOnceAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        MusicPlayTrackOnceAction action = new(_music, tracker, _channels);

        ActionResult result = await action.ExecuteAsync(
            Run(chat),
            Step("play_track_once", ("track_uri", "spotify:track:two"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        tracker.TryTake(owner, out PlayOnceResumeState armed).Should().BeTrue();
        armed.PriorTrackUri.Should().Be(TrackUri);
        tracker.TryPeek(chat, out _).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task A_song_that_could_not_be_played_once_leaves_nothing_to_resume(
        Guid chat,
        Guid owner
    )
    {
        PlayOnceResumeTracker tracker = new();
        _music
            .PlayTrackOnceAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure("no device", "NO_DEVICE"));
        MusicPlayTrackOnceAction action = new(_music, tracker, _channels);

        ActionResult result = await action.ExecuteAsync(
            Run(chat),
            Step("play_track_once", ("track_uri", "spotify:track:two"))
        );

        result.Succeeded.Should().BeFalse();
        tracker.TryPeek(owner, out _).Should().BeFalse();
    }

    public static TheoryData<Guid, Guid, int> MutedThenUnmutedFrom =>
        new()
        {
            { LinkedChannelsDatabase.YouTube, LinkedChannelsDatabase.Twitch, 70 },
            { LinkedChannelsDatabase.Twitch, LinkedChannelsDatabase.YouTube, 70 },
            // Another streamer has no level to give back, so the step's own fallback applies.
            { LinkedChannelsDatabase.Twitch, LinkedChannelsDatabase.UnlinkedYouTube, 30 },
        };

    [Theory]
    [MemberData(nameof(MutedThenUnmutedFrom))]
    public async Task Unmute_gives_back_the_level_muted_by_the_same_streamer_only(
        Guid mutedFrom,
        Guid unmutedFrom,
        int expected
    )
    {
        MuteVolumeMemory memory = new(
            new MemoryCacheService(
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<MemoryCacheService>.Instance
            )
        );
        _music.GetDevicesAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns([]);
        _music
            .SetVolumeAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        MusicVolumeMuteAction action = new(_music, memory, _channels);
        Hearing(volume: 70);
        await action.ExecuteAsync(Run(mutedFrom), Step("music_volume_mute"));
        Hearing(volume: 0);
        _music.ClearReceivedCalls();

        ActionResult result = await action.ExecuteAsync(
            Run(unmutedFrom),
            Step("music_volume_mute", ("unmuteVolume", "30"))
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await _music
            .Received(1)
            .SetVolumeAsync(unmutedFrom.ToString(), expected, Arg.Any<CancellationToken>());
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task Wrong_song_takes_the_request_out_of_the_history_of_the_main_channel(
        Guid chat,
        Guid owner
    )
    {
        await using AppDbContext db = _database.NewContext();
        AddRequest(db, LinkedChannelsDatabase.Twitch, "Song");
        AddRequest(db, LinkedChannelsDatabase.UnlinkedYouTube, "Song");
        foreach (EntityEntry<RequestRecord> added in db.ChangeTracker.Entries<RequestRecord>())
            added.Entity.RecordType = SongRequestHistory.PendingRecordType;
        await db.SaveChangesAsync();
        _music
            .GetQueueAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                new MusicQueue(
                    null,
                    [new MusicQueueItem("Song", "Artist", null, 180_000, "Viewer")]
                )
            );
        _music
            .RetractRequestAsync(Arg.Any<string>(), 0, Arg.Any<CancellationToken>())
            .Returns(RequestRetraction.Removed);
        SongWrongAction action = new(
            _music,
            db,
            TestMusicChat.Over(_chat),
            TestBuiltinComposer.Create(),
            NullLogger<SongWrongAction>.Instance,
            _channels
        );

        ActionResult result = await action.ExecuteAsync(Run(chat), Step("song_wrong"));

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await using AppDbContext after = _database.NewContext();
        after
            .Records.Where(row => row.RecordType == SongRequestHistory.PendingRecordType)
            .Select(row => row.BroadcasterId)
            .ToList()
            .Should()
            .ContainSingle()
            .Which.Should()
            .NotBe(owner);
    }

    public static TheoryData<string, string, Guid, Guid> BangerPlaylistsOfTheRequester =>
        new()
        {
            {
                BangerTargets.PerYear,
                "u1's Stream Bangers 2031",
                LinkedChannelsDatabase.YouTube,
                LinkedChannelsDatabase.Twitch
            },
            {
                BangerTargets.AllTime,
                "u1's Stream Bangers",
                LinkedChannelsDatabase.YouTube,
                LinkedChannelsDatabase.Twitch
            },
            {
                BangerTargets.AllTime,
                "u1's Stream Bangers",
                LinkedChannelsDatabase.UnlinkedYouTube,
                LinkedChannelsDatabase.UnlinkedYouTube
            },
        };

    [Theory]
    [MemberData(nameof(BangerPlaylistsOfTheRequester))]
    public async Task Banger_makes_the_requesters_playlist_on_the_account_of_the_main_channel(
        string target,
        string playlistName,
        Guid chat,
        Guid owner
    )
    {
        await _config.Service.UpdateConfigAsync(
            chat.ToString(),
            new UpdateMusicConfigDto { BangerTarget = target }
        );
        _manage
            .CreatePlaylistAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CreateMusicPlaylistDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new ContractPlaylist("new", playlistName, null, false, 0, null, "spotify")
                )
            );
        BangerBuiltin sut = Banger(
            new FakeTimeProvider(new DateTimeOffset(2031, 5, 1, 12, 0, 0, TimeSpan.Zero))
        );

        await sut.ExecuteAsync(Said(chat, AuthEnums.Platform.YouTube, "u1"));

        ChannelsAsked(_manage, nameof(IMusicProviderManageApi.CreatePlaylistAsync))
            .Should()
            .Equal(owner);
        ChannelsAsked(_manage, nameof(IMusicProviderManageApi.AddPlaylistTracksAsync))
            .Should()
            .Equal(owner);
        _manage
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<CreateMusicPlaylistDto>()
            .Should()
            .ContainSingle()
            .Which.Name.Should()
            .Be(playlistName);
    }

    [Theory]
    [MemberData(nameof(ChatAndMusicChannel))]
    public async Task Banger_without_a_playlist_likes_the_song_on_the_account_of_the_main_channel(
        Guid chat,
        Guid owner
    )
    {
        await _config.Service.UpdateConfigAsync(
            chat.ToString(),
            new UpdateMusicConfigDto { BangerAutoCreate = false }
        );

        Result<string> reply = await Banger(TimeProvider.System)
            .ExecuteAsync(Said(chat, AuthEnums.Platform.YouTube, "u1"));

        ChannelsAsked(_manage, nameof(IMusicProviderManageApi.SaveTracksAsync))
            .Should()
            .Equal(owner);
        reply.Value.Should().Contain("Liked Songs");
    }

    private BangerBuiltin Banger(TimeProvider clock) =>
        new(
            _music,
            _manage,
            MusicWriteQueueTestKit.Over(_manage),
            _config.Service,
            TestBuiltinComposer.Create(),
            NullLogger<BangerBuiltin>.Instance,
            clock
        );

    private ICommandAction AccountAction(string step)
    {
        IEventBus events = Substitute.For<IEventBus>();
        return step switch
        {
            "music_unsave_track" => new MusicUnsaveTrackAction(
                _music,
                MusicWriteQueueTestKit.Over(_manage),
                events,
                _channels
            ),
            "music_toggle_saved" => new MusicToggleSavedAction(
                _music,
                _manage,
                MusicWriteQueueTestKit.Over(_manage),
                events,
                _channels
            ),
            "music_remove_from_playlist" => new MusicRemoveFromPlaylistAction(
                _music,
                _manage,
                _channels
            ),
            "music_follow_artist" => new MusicFollowArtistAction(_music, _manage, _channels),
            "music_unfollow_artist" => new MusicUnfollowArtistAction(_music, _manage, _channels),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, "unknown step"),
        };
    }

    private static string ExpectedWrite(string step) =>
        step switch
        {
            "music_unsave_track" or "music_toggle_saved" => nameof(
                IMusicProviderManageApi.RemoveSavedTracksAsync
            ),
            "music_remove_from_playlist" => nameof(
                IMusicProviderManageApi.RemovePlaylistTracksAsync
            ),
            "music_follow_artist" => nameof(IMusicProviderManageApi.FollowAsync),
            "music_unfollow_artist" => nameof(IMusicProviderManageApi.UnfollowAsync),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, "unknown step"),
        };

    private void AccountWritesSucceed()
    {
        _manage
            .RemoveSavedTracksAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _manage
            .RemovePlaylistTracksAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _manage
            .FollowAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<MusicFollowTarget>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        _manage
            .UnfollowAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<MusicFollowTarget>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        // The song is saved already, so the toggle takes it out.
        _manage
            .AreTracksSavedAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success<IReadOnlyList<bool>>([true]));
    }

    private void Hearing(int volume, string? artistId = null) =>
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
                    Volume: volume,
                    RequestedBy: null,
                    Provider: "spotify",
                    TrackUri: TrackUri,
                    ArtistId: artistId
                )
            );
}
