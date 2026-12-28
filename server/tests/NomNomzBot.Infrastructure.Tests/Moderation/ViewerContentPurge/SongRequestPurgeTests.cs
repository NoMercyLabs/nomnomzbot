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

using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Music;
using NSubstitute;
using static NomNomzBot.Infrastructure.Tests.Music.MusicServiceDirectorIntakeTests;
using static NomNomzBot.Infrastructure.Tests.Music.MusicServiceSkipThroughDirectorTests;

namespace NomNomzBot.Infrastructure.Tests.Moderation.ViewerContentPurge;

/// <summary>A ban takes the banned viewer's song requests off the queue, and skips the song of theirs that plays.</summary>
public sealed class SongRequestPurgeTests
{
    private static readonly Guid BannedId = Guid.Parse("0192a000-0000-7000-8000-000000007c01");
    private static readonly Guid NamesakeId = Guid.Parse("0192a000-0000-7000-8000-000000007c02");

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task A_ban_skips_the_playing_song_only_when_the_banned_person_asked_for_it(
        bool bannedAsked,
        int skips
    )
    {
        Guid channelId = SpotifyChannel;
        IMusicService music = Substitute.For<IMusicService>();
        music
            .FindRequesterAsync("twitch", "troll-1", Arg.Any<CancellationToken>())
            .Returns(BannedId);
        // Both people are shown with the same name.
        music
            .GetNowPlayingAsync(channelId.ToString(), Arg.Any<CancellationToken>())
            .Returns(
                new NowPlaying(
                    TrackName: "Song",
                    Artist: "Artist",
                    Album: null,
                    ImageUrl: null,
                    DurationMs: 200_000,
                    ProgressMs: 1_000,
                    IsPlaying: true,
                    Volume: 50,
                    RequestedBy: "Sam",
                    Provider: "spotify",
                    RequesterUserId: bannedAsked ? BannedId : NamesakeId
                )
            );
        music
            .SkipAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());
        SongRequestPurge sut = new(
            music,
            new(),
            new(
                AuthTestBuilder.NewContext(),
                Substitute.For<IChannelRegistry>(),
                new CurrentTenantService()
            )
        );

        int purged = await sut.PurgeAsync(
            new(channelId, "twitch", "troll-1", "Sam", "sam", "moderator")
        );

        purged.Should().Be(skips);
        await music
            .Received(skips)
            .SkipAsync(channelId.ToString(), "moderator", "twitch", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_ban_removes_two_queued_songs_and_skips_the_playing_one_and_the_queue_event_drops_them()
    {
        // s1 plays (requested by viewer-s1); the troll queued t2 and t3 under the same name; viewer-s9 is innocent.
        (MusicService sut, RecordingHttpHandler handler, _, RecordingEventBus bus, _) =
            await PlayingAsync("s1", "s9");
        (await RequestAsync(sut, handler, "t2", "viewer-s1")).IsSuccess.Should().BeTrue();
        (await RequestAsync(sut, handler, "t3", "viewer-s1")).IsSuccess.Should().BeTrue();
        // The reader cache holds a reading for one second only; after that the service asks Spotify, so
        // Spotify must keep answering that s1 plays, however slow this run is.
        handler.ClearRoutes();
        handler.RespondWhen(
            r =>
                r.Method == HttpMethod.Get
                && r.RequestUri!.AbsolutePath.EndsWith("/me/player", StringComparison.Ordinal),
            HttpStatusCode.OK,
            """
            {"item":{"name":"Song s1","uri":"spotify:track:s1","duration_ms":200000,"artists":[{"name":"Artist"}],"album":{"name":"Album","images":[]}},"is_playing":true,"progress_ms":1000}
            """
        );
        handler.RespondWhen(_ => true, HttpStatusCode.NoContent);
        NowPlaying? before = await sut.GetNowPlayingAsync(SpotifyChannel.ToString());
        before.Should().NotBeNull();
        before.IsPlaying.Should().BeTrue();
        before.RequestedBy.Should().Be("viewer-s1");
        MainChannel mainChannel = new(
            AuthTestBuilder.NewContext(),
            Substitute.For<IChannelRegistry>(),
            new CurrentTenantService()
        );
        ViewerContentPurgeHandler purgeHandler = new(
            [new SongRequestPurge(sut, new(), mainChannel)],
            new(AuthTestBuilder.NewContext()),
            NullLogger<ViewerContentPurgeHandler>.Instance
        );

        await purgeHandler.HandleAsync(
            new UserBannedEvent
            {
                BroadcasterId = SpotifyChannel,
                TargetUserId = "troll-1",
                TargetDisplayName = "viewer-s1",
                TargetLogin = "viewer-s1",
                ModeratorUserId = "0192a000-0000-7000-8000-000000007c99",
            }
        );

        (await sut.GetQueueAsync(SpotifyChannel.ToString()))
            .Queue.Select(i => i.TrackName)
            .Should()
            .Equal("Song s9");
        bus.Published.OfType<SongSkippedEvent>()
            .Should()
            .ContainSingle(e => e.TrackName == "Song s1");
        SongRequestQueueChangedEvent last = bus
            .Published.OfType<SongRequestQueueChangedEvent>()
            .Last();
        last.Items.Select(i => i.Title).Should().Equal("Song s9");
        last.Items.Should().NotContain(i => i.RequestedBy == "viewer-s1");
    }
}
