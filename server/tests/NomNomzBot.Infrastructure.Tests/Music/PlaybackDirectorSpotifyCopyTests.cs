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
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.ValueObjects;
using static NomNomzBot.Infrastructure.Tests.Music.PlaybackDirectorTestKit;

namespace NomNomzBot.Infrastructure.Tests.Music;

// Stoney, 2026-12-04, on the music page: "the queue is stuck". Live journal: Spotify played a lined-up request as
// another copy of the same song (another track id, "(feat. ...)" for "[feat. ...]", the same length to the ms).
// The director never saw its request play and waited for it "in Spotify's queue" through every later song.
public sealed partial class PlaybackDirectorTests
{
    private const string OwnerTrack = "spotify:track:owner";
    private const string CopyUri = "spotify:track:copy";
    private const int OutlanderMs = 267_546;

    private static PlaybackItem Outlander(string id = "o") =>
        new(
            id,
            "stoney",
            EngineKind.Spotify,
            "spotify:track:requested",
            "Outlander - The Skye Boat Song (Extended) [feat. Raya Yarbrough]",
            ["Bear McCreary", "Raya Yarbrough"],
            null,
            OutlanderMs,
            "Stoney_Eagle"
        );

    private static EngineReport CopyPlays(int progressMs = 1_000, string? title = null) =>
        new(
            EngineKind.Spotify,
            CopyUri,
            true,
            progressMs,
            OutlanderMs,
            Title: title ?? "Outlander - The Skye Boat Song (Extended) (feat. Raya Yarbrough)"
        );

    /// <summary>The owner's track has 10 s left when the request comes in, so it lines up at once.</summary>
    private static async Task<Rig> LinedUpBehindOwnerMusic(PlaybackItem song)
    {
        Rig rig = new();
        await rig.OwnerPlays(rig.Spotify, OwnerTrack, 190_000);
        await rig.Request(song);
        await rig.Spotify.EmitAsync(new TrackEnded(EngineKind.Spotify, OwnerTrack));

        return rig;
    }

    [Fact]
    public async Task A_lined_up_request_that_Spotify_plays_as_another_copy_counts_as_played()
    {
        PlaybackItem song = Outlander();
        Rig rig = await LinedUpBehindOwnerMusic(song);

        await rig.Spotify.EmitAsync(CopyPlays());

        rig.QueueIds.Should().BeEmpty();
        rig.Director.State.Should().Be(PlaybackState.Playing(EngineKind.Spotify, song));
        rig.Bus.Published.OfType<SongRequestPlayedEvent>()
            .Select(e => e.ItemId)
            .Should()
            .Equal("o");
        rig.Journal.Select(e => e.Reason).Should().NotContain("waiting_in_spotify_queue");
    }

    [Fact]
    public async Task The_next_request_lines_up_while_the_copy_nears_its_end()
    {
        PlaybackItem song = Outlander();
        Rig rig = await LinedUpBehindOwnerMusic(song);
        await rig.Spotify.EmitAsync(CopyPlays());

        await rig.Request(Item("c", owner: "carol"));
        await rig.Spotify.EmitAsync(CopyPlays(OutlanderMs - 10_000));

        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("QueueNext", "o"), new EngineCall("QueueNext", "c"));
    }

    [Fact]
    public async Task A_song_of_the_same_length_with_another_title_is_not_the_request()
    {
        PlaybackItem song = Outlander();
        Rig rig = await LinedUpBehindOwnerMusic(song);
        rig.Spotify.Held.Add("o");

        await rig.Spotify.EmitAsync(CopyPlays(title: "A Lover's Tale"));

        rig.QueueIds.Should().Equal("o");
        rig.Bus.Published.OfType<SongRequestPlayedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task A_lined_up_request_Spotify_still_holds_waits_its_turn()
    {
        Rig rig = await LinedUpBehindOwnerMusic(Outlander());
        rig.Spotify.Held.Add("o");
        await rig.OwnerPlays(rig.Spotify, "spotify:track:owner-queue", 1_000);

        rig.Clock.Advance(TimeSpan.FromSeconds(11));
        await rig.Director.CheckDeadlinesAsync();

        rig.Journal.Last().Reason.Should().Be("waiting_in_spotify_queue");
        rig.QueueIds.Should().Equal("o");
    }

    [Fact]
    public async Task A_lined_up_request_Spotify_no_longer_holds_is_sent_again_at_the_next_song_end()
    {
        Rig rig = await LinedUpBehindOwnerMusic(Outlander());
        await rig.OwnerPlays(rig.Spotify, "spotify:track:next-owner", 1_000);

        rig.Clock.Advance(TimeSpan.FromSeconds(11));
        await rig.Director.CheckDeadlinesAsync();
        await rig.Spotify.EmitAsync(new TrackEnded(EngineKind.Spotify, "spotify:track:next-owner"));

        rig.Journal.Select(e => e.Reason).Should().NotContain("waiting_in_spotify_queue");
        rig.Spotify.Calls.Should()
            .Equal(new EngineCall("QueueNext", "o"), new EngineCall("Start", "o"));
        rig.QueueIds.Should().Equal("o");
    }
}
