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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Music;
using NomNomzBot.Infrastructure.Tests.Platform.Deployment;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.BackgroundServices;

/// <summary>
/// Proves E4's poller leg: <see cref="MusicStatePollingService"/> publishes <see cref="PlaybackStateChangedEvent"/>
/// only when a channel's playback state actually changed (track/play-flip/seek-drift), never on a repeat
/// observation of the same state, and that one channel's failure never stops the rest of the tick or crashes the
/// loop — with a capped backoff so a dead channel is not hammered every tick.
/// </summary>
public sealed partial class MusicStatePollingServiceTests
{
    private static readonly Guid ChannelA = Guid.Parse("0192a000-0000-7000-8000-0000000f1001");
    private static readonly Guid ChannelB = Guid.Parse("0192a000-0000-7000-8000-0000000f1002");

    /// <summary>The 2026-08-25 outage, as a test. A Spotify call hit HttpClient's 100s timeout, which
    /// raises TaskCanceledException — a subclass of OperationCanceledException — so the poller's
    /// `ex is not OperationCanceledException` filters did NOT catch it. It escaped the per-channel catch,
    /// aborted the sweep for every other channel, escaped ExecuteAsync, and with
    /// BackgroundServiceExceptionBehavior.StopHost took the entire bot down (5 crash-loop restarts,
    /// 502 dashboard). Both filters now key on the cancellation TOKEN instead of the exception type.</summary>
    [Fact]
    public async Task A_provider_timeout_is_survived_and_never_aborts_the_other_channels()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider _,
            RecordingInputSink _
        ) = Build([ChannelA, ChannelB]);
        music.SetThrowsTimeout(ChannelA);
        music.SetResponse(ChannelB, NowPlayingState("Song B", isPlaying: true, progressMs: 1_000));

        // Must not throw: before the fix this propagated straight out and killed the host.
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().Contain(ChannelB, "one channel timing out must not abort the sweep");
        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Should()
            .HaveCount(
                1,
                "the healthy channel still publishes its state despite the other timing out"
            );
    }

    [Fact]
    public async Task A_channel_connected_only_through_the_token_vault_is_polled()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider _,
            RecordingInputSink _,
            RegisteredSpotifyStub _
        ) = BuildWithProvider([], vaultOnlyChannels: [ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>().Should().ContainSingle();
    }

    // Stoney 2026-11-10: "the youtube info did show up very brievly and then got replaced with the spotify
    // info". While a video request plays, the polled Spotify song is the one that waits, not the one heard.
    [Fact]
    public async Task While_a_video_request_plays_the_waiting_Spotify_song_is_fed_to_its_engine_and_never_published()
    {
        IPlaybackStateReader director = Substitute.For<IPlaybackStateReader>();
        IEngineFeed feed = Substitute.For<IEngineFeed>();
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _,
            RegisteredSpotifyStub _
        ) = BuildWithProvider([ChannelA], engineFeed: feed, playbackState: director);
        music.SetResponse(
            ChannelA,
            NowPlayingState("Own song", true, 1_000, trackUri: "spotify:track:own")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        PlaybackItem video = new(
            "yt1",
            "viewer",
            EngineKind.YouTube,
            "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            "A video",
            ["Artist"],
            null,
            180_000,
            "viewer"
        );
        director.StateOf(ChannelA).Returns(PlaybackState.Playing(EngineKind.YouTube, video));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Own song", false, 195_000, trackUri: "spotify:track:own")
        );
        clock.Advance(TimeSpan.FromSeconds(5));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Should()
            .ContainSingle("the paused Spotify song must not replace the video's info")
            .Which.TrackName.Should()
            .Be("Own song");
        await feed.Received(2)
            .ObservePollAsync(ChannelA, Arg.Any<TrackInfo?>(), Arg.Any<CancellationToken>());

        director.StateOf(ChannelA).Returns(PlaybackState.Playing(EngineKind.Spotify, null));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Next song", true, 500, trackUri: "spotify:track:next")
        );
        clock.Advance(TimeSpan.FromSeconds(5));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Should()
            .HaveCount(2)
            .And.Subject.Last()
            .TrackName.Should()
            .Be("Next song");
    }

    // Stoney 2026-11-24: "my overlay does not show the current track when switching to youtube music,
    // streamdeck is doing it right" and "also not seeing my name after it refreshed".
    [Fact]
    public async Task While_another_engine_plays_the_overlay_gets_the_heard_song_with_its_requester()
    {
        IPlaybackStateReader director = Substitute.For<IPlaybackStateReader>();
        IEngineFeed feed = Substitute.For<IEngineFeed>();
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _,
            RegisteredSpotifyStub _
        ) = BuildWithProvider([ChannelA], engineFeed: feed, playbackState: director);
        music.SetResponse(
            ChannelA,
            NowPlayingState("Own song", true, 1_000, trackUri: "spotify:track:own")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        PlaybackItem video = new(
            "yt1",
            "Stoney_Eagle",
            EngineKind.YouTube,
            "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
            "A video",
            ["Artist"],
            null,
            180_000,
            "Stoney_Eagle"
        );
        director.StateOf(ChannelA).Returns(PlaybackState.Playing(EngineKind.YouTube, video));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Own song", false, 195_000, trackUri: "spotify:track:own")
        );
        music.SetHeard(
            ChannelA,
            NowPlayingState(
                "A video",
                true,
                2_000,
                trackUri: "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
                requestedBy: "Stoney_Eagle"
            ) with
            {
                Provider = "youtube",
            }
        );
        clock.Advance(TimeSpan.FromSeconds(5));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        PlaybackStateChangedEvent last = bus.Published.OfType<PlaybackStateChangedEvent>().Last();
        last.TrackName.Should().Be("A video", "the overlay shows the song that is heard");
        last.Provider.Should().Be("youtube");
        last.RequestedBy.Should().Be("Stoney_Eagle");
        last.FedToEngine.Should().BeFalse("the heard song was not fed to the Spotify engine");
        await feed.Received(2)
            .ObservePollAsync(ChannelA, Arg.Any<TrackInfo?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Same_state_observed_twice_publishes_only_once()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider _,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        await sut.PollAllChannelsOnceAsync(CancellationToken.None); // clock unchanged — identical observation.

        bus.Published.OfType<PlaybackStateChangedEvent>().Should().HaveCount(1);
    }

    [Fact]
    public async Task Track_change_publishes_the_new_track()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        clock.Advance(TimeSpan.FromSeconds(5)); // the next safety poll is due
        music.SetResponse(ChannelA, NowPlayingState("Song B", isPlaying: true, progressMs: 500));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        List<PlaybackStateChangedEvent> published =
        [
            .. bus.Published.OfType<PlaybackStateChangedEvent>(),
        ];
        published.Should().HaveCount(2);
        published[1].TrackName.Should().Be("Song B");
    }

    [Fact]
    public async Task A_new_track_uri_raises_TrackChanged_once_with_every_field()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", true, 1_000, trackUri: "spotify:track:a")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        bus.Published.OfType<TrackChangedEvent>()
            .Should()
            .BeEmpty("the first observation is a baseline, not a change");

        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song B", true, 500, trackUri: "spotify:track:b")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song B", true, 5_500, trackUri: "spotify:track:b")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        TrackChangedEvent raised = bus.Published.OfType<TrackChangedEvent>().Single();
        raised.BroadcasterId.Should().Be(ChannelA);
        raised.TrackName.Should().Be("Song B");
        raised.Artist.Should().Be("Artist");
        raised.TrackUri.Should().Be("spotify:track:b");
        raised.DurationMs.Should().Be(200_000);
        raised.Provider.Should().Be("spotify");
        raised.AlbumArtUrl.Should().BeNull();
    }

    [Fact]
    public async Task Pause_and_volume_changes_on_the_same_track_raise_no_TrackChanged()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", true, 1_000, trackUri: "spotify:track:a")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", true, 6_000, volumePercent: 30, trackUri: "spotify:track:a")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", false, 6_000, volumePercent: 30, trackUri: "spotify:track:a")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>().Should().HaveCount(3);
        bus.Published.OfType<TrackChangedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task The_same_title_under_a_new_track_uri_still_raises_TrackChanged()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(
            ChannelA,
            NowPlayingState("Intro", true, 1_000, trackUri: "spotify:track:one")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Intro", true, 10, trackUri: "spotify:track:two")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<TrackChangedEvent>()
            .Single()
            .TrackUri.Should()
            .Be("spotify:track:two");
    }

    /// <summary>S-MUSIC-5b: the poller's own <see cref="PlaybackStateChangedEvent"/> publish (a Spotify-app
    /// state change the bot didn't cause) must carry the requester too — the SAME fact
    /// <see cref="MusicService.GetNowPlayingAsync"/> already resolved onto <see cref="NowPlaying.RequestedBy"/>,
    /// just forwarded instead of dropped.</summary>
    [Fact]
    public async Task Requested_track_publishes_the_requester()
    {
        (MusicStatePollingService sut, RecordingEventBus bus, FakeMusicService music, _, _) =
            Build([ChannelA]);
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", isPlaying: true, progressMs: 1_000, requestedBy: "viewer1")
        );

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Single()
            .RequestedBy.Should()
            .Be("viewer1");
    }

    /// <summary>
    /// The requester can be learned a poll after the track started (the request is matched once the provider
    /// reports its uri). The overlay must then get the name, not keep "nobody" until the next track.
    /// </summary>
    [Fact]
    public async Task A_requester_learned_mid_track_publishes_again()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", isPlaying: true, progressMs: 6_000, requestedBy: "MoehDev")
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Select(e => e.RequestedBy)
            .Should()
            .Equal(null, "MoehDev");
    }

    /// <summary>The negative half: the streamer's own track carries no requester at all — null, not "".</summary>
    [Fact]
    public async Task A_track_nobody_requested_publishes_no_requester()
    {
        (MusicStatePollingService sut, RecordingEventBus bus, FakeMusicService music, _, _) =
            Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>().Single().RequestedBy.Should().BeNull();
    }

    [Fact]
    public async Task Pause_flip_publishes_the_new_play_state()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: false, progressMs: 6_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        List<PlaybackStateChangedEvent> published =
        [
            .. bus.Published.OfType<PlaybackStateChangedEvent>(),
        ];
        published.Should().HaveCount(2);
        published[1].IsPlaying.Should().BeFalse();
        published[1].TrackName.Should().Be("Song A");
    }

    /// <summary>The Samsung-Connect-target bug: a provider blipping to "nothing playing" for a single tick
    /// (some Spotify Connect targets — smart TVs in particular — drop their device-presence heartbeat for a
    /// tick or two while genuinely still playing) must NOT flap the overlay's isPlaying — that reads as the
    /// widget's play/pause toggling and its progress bar snapping to 0 and back. One null tick publishes
    /// nothing; the last known playing state stands until the blip either resolves or is confirmed real.</summary>
    [Fact]
    public async Task A_single_null_poll_is_absorbed_and_does_not_publish_a_stop()
    {
        (MusicStatePollingService sut, RecordingEventBus bus, FakeMusicService music, _, _) =
            Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.SetResponse(ChannelA, null); // one tick of "nothing playing" — the blip
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Should()
            .HaveCount(1, "a single null tick must not publish a stop — only the initial baseline");

        // The blip resolves on the very next tick, back to the same track — must NOT publish either, since
        // nothing about the actually-visible state ever changed from the overlay's point of view.
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Should()
            .HaveCount(1, "the blip resolving back to the unchanged state publishes nothing new");
    }

    /// <summary>The other half: a real stop (the null persists) must still surface, just after
    /// confirmation instead of on the first tick.</summary>
    [Fact]
    public async Task A_null_poll_confirmed_over_consecutive_ticks_publishes_a_real_stop()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.SetResponse(ChannelA, null);
        for (int tick = 0; tick < MusicStatePollingService.NullConfirmationTicks; tick++)
        {
            clock.Advance(TimeSpan.FromSeconds(5));
            await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        }

        List<PlaybackStateChangedEvent> published =
        [
            .. bus.Published.OfType<PlaybackStateChangedEvent>(),
        ];
        published
            .Should()
            .HaveCount(2, "the confirmed stop publishes once the blip window is exhausted");
        published[1].IsPlaying.Should().BeFalse();
    }

    [Fact]
    public async Task Seek_jump_beyond_drift_tolerance_publishes_again()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        // 10s of real time passes (matching the poll cadence); a genuine seek jumps far past the ~11,000ms
        // the natural-progression math would expect, well beyond the drift tolerance.
        clock.Advance(TimeSpan.FromSeconds(10));
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 90_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>().Should().HaveCount(2);
    }

    [Fact]
    public async Task Natural_progression_within_tolerance_does_not_publish_again()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        // 10s of real time passes and progress advances by exactly 10s — ordinary continuous playback, not a
        // seek. Must NOT be treated as a change (rail: publish ONLY on actual state change).
        clock.Advance(TimeSpan.FromSeconds(10));
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 11_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        bus.Published.OfType<PlaybackStateChangedEvent>().Should().HaveCount(1);
    }

    [Fact]
    public async Task Volume_only_change_publishes_too()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", isPlaying: true, progressMs: 1_000, volumePercent: 80)
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        // Nothing about track/play-state/seek changed — only the device volume did (streamer's phone,
        // hardware knob, another app). This must still publish so a Stream Deck mute key can reflect it
        // within one poll tick instead of waiting on its own separate fallback resync.
        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", isPlaying: true, progressMs: 6_000, volumePercent: 35)
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        List<PlaybackStateChangedEvent> published =
        [
            .. bus.Published.OfType<PlaybackStateChangedEvent>(),
        ];
        published.Should().HaveCount(2);
        published[1].VolumePercent.Should().Be(35);
    }

    [Fact]
    public async Task Permission_flip_with_nothing_else_changed_publishes_too()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        // An ad break starts mid-track: Spotify now disallows skipping next. Track/play-state/volume/seek
        // are all otherwise identical — this must still publish so a Stream Deck skip key dims in real time
        // instead of only failing silently on the next press.
        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", isPlaying: true, progressMs: 6_000, canSkipNext: false)
        );
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        List<PlaybackStateChangedEvent> published =
        [
            .. bus.Published.OfType<PlaybackStateChangedEvent>(),
        ];
        published.Should().HaveCount(2);
        published[1].CanSkipNext.Should().BeFalse();
    }

    [Fact]
    public async Task One_channel_throwing_does_not_stop_the_others_in_the_same_tick()
    {
        (MusicStatePollingService sut, RecordingEventBus bus, FakeMusicService music, _, _) =
            Build([ChannelA, ChannelB]);
        music.SetThrows(ChannelA);
        music.SetResponse(ChannelB, NowPlayingState("Song B", isPlaying: true, progressMs: 0));

        Func<Task> act = () => sut.PollAllChannelsOnceAsync(CancellationToken.None);

        await act.Should().NotThrowAsync();
        PlaybackStateChangedEvent published = bus
            .Published.OfType<PlaybackStateChangedEvent>()
            .Single();
        published.BroadcasterId.Should().Be(ChannelB);
    }

    [Fact]
    public async Task Failing_channel_backs_off_then_retries_after_the_window_elapses()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus _,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetThrows(ChannelA);

        await sut.PollAllChannelsOnceAsync(CancellationToken.None); // attempt 1 — fails, starts 30s backoff.
        music.Calls.Should().HaveCount(1);

        // Still inside the backoff window — skipped without a second attempt.
        clock.Advance(TimeSpan.FromSeconds(5));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        music.Calls.Should().HaveCount(1);

        // Past the 30s window — eligible again.
        clock.Advance(TimeSpan.FromSeconds(26));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        music.Calls.Should().HaveCount(2);
    }

    /// <summary>
    /// Owner, 2026-12-03: "add more resiliency to the whole bot and prevent stupid failures like these". A reply
    /// the bot cannot read (live: Spotify's "progress_ms": null) is not an overloaded provider; growing the wait
    /// to 5 minutes kept the now-playing data stale long after Spotify sent good data again. A data error keeps
    /// the base 30 s retry and never grows.
    /// </summary>
    [Fact]
    public async Task A_reply_the_bot_cannot_read_retries_every_30s_and_the_wait_never_grows()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus _,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetThrowsJson(ChannelA);

        for (int attempt = 1; attempt <= 4; attempt++)
        {
            await sut.PollAllChannelsOnceAsync(CancellationToken.None);
            music.Calls.Should().HaveCount(attempt);
            clock.Advance(TimeSpan.FromSeconds(31));
        }
    }

    /// <summary>
    /// The song-request queue advances off playback CHANGES, but a handover that could not land — the
    /// streamer's player was closed, the token had died — leaves requests waiting with nothing at the
    /// provider, and a paused or unchanging player publishes no further change to wake the reconciler.
    /// The poller therefore asks on EVERY tick, including a tick that publishes nothing, so the queue
    /// resumes by itself rather than waiting for a viewer to request another song.
    /// </summary>
    [Fact]
    public async Task Every_tick_asks_to_un_stick_the_song_request_queue_even_when_nothing_changed()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink handover
        ) = Build([ChannelA, ChannelB]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        music.SetResponse(ChannelB, NowPlayingState("Song B", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        int publishedAfterFirstTick = bus.Published.Count;
        // Five seconds on, the tracks have moved on by the same five seconds: no change to publish.
        clock.Advance(TimeSpan.FromSeconds(5));
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 6_000));
        music.SetResponse(ChannelB, NowPlayingState("Song B", isPlaying: true, progressMs: 6_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        // The second tick observes identical state and publishes nothing — and must still ask, for BOTH
        // channels: which channels were asked is the distinction, not how many calls were made.
        bus.Published.Count.Should()
            .Be(publishedAfterFirstTick, "unchanged state publishes nothing");
        // Order-insensitive on purpose: the candidate-channel query is a Distinct() with no ORDER BY,
        // so no real database promises an order. The multiset is the contract - every connected channel
        // asked exactly once per tick, twice over two ticks.
        handover
            .Calls.Should()
            .BeEquivalentTo(
                new[]
                {
                    ChannelA.ToString(),
                    ChannelB.ToString(),
                    ChannelA.ToString(),
                    ChannelB.ToString(),
                }
            );
    }

    /// <summary>
    /// A connection the vault has flipped to <c>needs_reauth</c> must leave the poll set entirely.
    /// Eligibility used to read only the legacy <c>Services</c> mirror, which keeps its <c>AccessToken</c>
    /// after the canonical connection is marked dead — so a channel whose token Spotify had been rejecting
    /// for days was still polled once per second, forever, producing the 401 flood in the 2026-09-04 logs.
    /// This is the poller half of the fix; the provider half persists the 401 so the flip happens at all.
    /// </summary>
    [Fact]
    public async Task A_channel_whose_connection_needs_reauth_is_not_polled()
    {
        (MusicStatePollingService sut, _, FakeMusicService music, _, _) = Build(
            [ChannelA, ChannelB],
            needsReauth: [ChannelB]
        );
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));
        music.SetResponse(ChannelB, NowPlayingState("Song B", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().Contain(ChannelA, "a healthy connection is still polled");
        music
            .Calls.Should()
            .NotContain(
                ChannelB,
                "a connection marked needs_reauth must stop being polled, not be retried every second"
            );
    }

    [Fact]
    public async Task Only_the_lease_holding_colour_polls_music_and_the_successor_takes_over_after_the_handover()
    {
        // Two colours polling Spotify spend the budget twice and both hand the same request to the player.
        TwoColourDeployment deployment = await TwoColourDeployment.StartAsync();
        (
            MusicStatePollingService blue,
            _,
            FakeMusicService blueMusic,
            _,
            RecordingInputSink blueHandover
        ) = Build([ChannelA], instanceGate: deployment.Blue);
        (
            MusicStatePollingService green,
            _,
            FakeMusicService greenMusic,
            FakeTimeProvider greenClock,
            RecordingInputSink greenHandover
        ) = Build([ChannelA], instanceGate: deployment.Green);
        blueMusic.SetResponse(
            ChannelA,
            NowPlayingState("Song A", isPlaying: true, progressMs: 1_000)
        );
        greenMusic.SetResponse(
            ChannelA,
            NowPlayingState("Song A", isPlaying: true, progressMs: 1_000)
        );

        await blue.PollAllChannelsOnceAsync(CancellationToken.None);
        await green.PollAllChannelsOnceAsync(CancellationToken.None);

        blueMusic.Calls.Should().Equal(ChannelA);
        blueHandover.Calls.Should().Equal(ChannelA.ToString());
        greenMusic.Calls.Should().BeEmpty("a standby never calls the music provider");
        greenHandover.Calls.Should().BeEmpty("a standby never hands a request to the player");

        await deployment.HandOverAsync();
        greenClock.Advance(TimeSpan.FromSeconds(2));
        await blue.PollAllChannelsOnceAsync(CancellationToken.None);
        await green.PollAllChannelsOnceAsync(CancellationToken.None);

        blueMusic.Calls.Should().Equal(ChannelA);
        greenMusic.Calls.Should().Equal(ChannelA);
        greenHandover.Calls.Should().Equal(ChannelA.ToString());

        await deployment.StopAsync();
    }

    private static (
        MusicStatePollingService Sut,
        RecordingEventBus Bus,
        FakeMusicService MusicService,
        FakeTimeProvider Clock,
        RecordingInputSink Handover
    ) Build(
        IReadOnlyList<Guid> connectedChannels,
        IReadOnlyList<Guid>? needsReauth = null,
        bool? watched = true,
        IActiveInstanceGate? instanceGate = null
    )
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink handover,
            RegisteredSpotifyStub _
        ) = BuildWithProvider(connectedChannels, needsReauth, watched, instanceGate);
        return (sut, bus, music, clock, handover);
    }

    /// <summary>Same as <see cref="Build"/>, but also hands back the registered provider stub so a test can
    /// drive <see cref="RegisteredSpotifyStub.CoolingUntil"/> — every other test uses <see cref="Build"/>.</summary>
    private static (
        MusicStatePollingService Sut,
        RecordingEventBus Bus,
        FakeMusicService MusicService,
        FakeTimeProvider Clock,
        RecordingInputSink Handover,
        RegisteredSpotifyStub Provider
    ) BuildWithProvider(
        IReadOnlyList<Guid> connectedChannels,
        IReadOnlyList<Guid>? needsReauth = null,
        bool? watched = true,
        IActiveInstanceGate? instanceGate = null,
        IReadOnlyList<Guid>? vaultOnlyChannels = null,
        IEngineFeed? engineFeed = null,
        IPlaybackStateReader? playbackState = null,
        SongRequestQueueStore? queues = null,
        IPlayOnceResumeTracker? resumeTracker = null
    )
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        // Connected through the token vault only: a live connection row and no legacy Services row.
        foreach (Guid channelId in vaultOnlyChannels ?? [])
            db.IntegrationConnections.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    BroadcasterId = channelId,
                    Provider = "spotify",
                    Status = AuthEnums.IntegrationStatus.Connected,
                    ProviderAccountId = $"spotify-{channelId:N}",
                }
            );
        foreach (Guid channelId in connectedChannels)
        {
            db.Services.Add(
                new()
                {
                    Id = Guid.NewGuid().ToString(),
                    Name = "spotify",
                    BroadcasterId = channelId,
                    Enabled = true,
                    AccessToken = "test-access-token",
                }
            );
            // The legacy Services row alone no longer makes a channel eligible: it keeps its AccessToken
            // even after the canonical connection is flipped to needs_reauth, which is how dead credentials
            // stayed in the 1s poll set. Eligibility reads IntegrationConnection.Status, so a "connected"
            // channel in these tests needs the connection that says so. Verified 1:1 against production:
            // every Services row has exactly one matching IntegrationConnection.
            db.IntegrationConnections.Add(
                new()
                {
                    Id = Guid.NewGuid(),
                    BroadcasterId = channelId,
                    Provider = "spotify",
                    Status = (needsReauth?.Contains(channelId) == true) switch
                    {
                        true => AuthEnums.IntegrationStatus.NeedsReauth,
                        false => AuthEnums.IntegrationStatus.Connected,
                    },
                    ProviderAccountId = $"spotify-{channelId:N}",
                }
            );
        }
        db.SaveChanges();

        RecordingEventBus bus = new();
        FakeMusicService music = new();
        FakeTimeProvider clock = new(new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        RegisteredSpotifyStub provider = new();

        PollerScopeFactory scopes = new(
            db,
            music,
            provider,
            instanceGate: instanceGate,
            playbackState: playbackState,
            queues: queues,
            resumeTracker: resumeTracker
        );
        // Which cadence tier the channel sits in: true = known and live (full speed when playing), false =
        // known but offline with nobody watching (idle tier), null = the registry has not seen it yet.
        // Defaulting to true is the production shape; a bare substitute returns null for every Get, which is
        // the "not seen yet" tier and would make most of these tests measure the wrong thing.
        IChannelRegistry channelRegistry = Substitute.For<IChannelRegistry>();
        channelRegistry
            .Get(Arg.Any<Guid>())
            .Returns(call =>
                watched is null ? null : Context(call.Arg<Guid>(), isLive: watched.Value)
            );
        MusicStatePollingService sut = new(
            scopes,
            bus,
            clock,
            channelRegistry,
            engineFeed ?? Substitute.For<IEngineFeed>(),
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            NullLogger<MusicStatePollingService>.Instance
        );

        return (sut, bus, music, clock, scopes.Handover, provider);
    }

    /// <summary>
    /// A YouTube-only channel running on the app-level API key has no music connection row at all. When its
    /// request could not be handed over (the Audio widget was closed), the poller's recovery tick is the only
    /// thing that hands it over once the widget opens — so the poller must reach a channel with waiting
    /// requests through a provider that works without a connection, or that queue stalls for good.
    /// </summary>
    [Fact]
    public async Task A_keyless_provider_channel_with_a_waiting_request_gets_the_recovery_handover()
    {
        MusicTestDbContext db = MusicTestDbContext.New();
        FakeMusicService music = new();
        PollerScopeFactory scopes = new(
            db,
            music,
            new RegisteredSpotifyStub { Name = "youtube", Keyless = true }
        );
        scopes
            .Queues.GetOrCreate(ChannelA.ToString())
            .Enqueue(
                "viewer1",
                new SongRequestEntry(
                    "https://www.youtube.com/watch?v=dQw4w9WgXcQ",
                    "Waiting Song",
                    "Some Artist",
                    ImageUrl: null,
                    DurationMs: 180_000,
                    "viewer1",
                    Cost: 0,
                    RequesterUserId: null,
                    Code: ""
                )
            );
        // An empty queue on another key-only channel has nothing to recover — it stays out of the sweep.
        scopes.Queues.GetOrCreate(ChannelB.ToString());
        IChannelRegistry channelRegistry = Substitute.For<IChannelRegistry>();
        channelRegistry
            .Get(Arg.Any<Guid>())
            .Returns(call => Context(call.Arg<Guid>(), isLive: true));
        MusicStatePollingService sut = new(
            scopes,
            new RecordingEventBus(),
            new FakeTimeProvider(new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)),
            channelRegistry,
            Substitute.For<IEngineFeed>(),
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            NullLogger<MusicStatePollingService>.Instance
        );

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        scopes.Handover.Calls.Should().Equal(ChannelA.ToString());
        scopes
            .Handover.Sent.Should()
            .ContainSingle("only the channel with a waiting request is recovered")
            .Which.Should()
            .Match<(Guid ChannelId, PlaybackInput Input)>(s =>
                s.ChannelId == ChannelA && s.Input is RequestAdded
            );
    }

    /// <summary>
    /// V-B5.1: the frozen-queue bug. A channel cooling down after a 429 (<see cref="IMusicProvider.TryGetCoolingUntil"/>)
    /// must be skipped outright — no <c>GetNowPlayingAsync</c> call (it would just be rejected again), no
    /// publish (a 429 is never "nothing playing"), and no recovery handover (it would only draw another call).
    /// Before this gate, a rate-limited channel's null response was read as "player stopped": backoff was
    /// cleared, IsPlaying:false was published, and the recovery handover ran every tick regardless.
    /// </summary>
    [Fact]
    public async Task A_cooling_channel_is_skipped_entirely_no_call_no_publish_no_handover()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink handover,
            RegisteredSpotifyStub provider
        ) = BuildWithProvider([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));

        // Establish a baseline observation first, same as a real channel would have before ever hitting 429.
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        music.Calls.Should().HaveCount(1);
        int handoverCallsBeforeCooling = handover.Calls.Count;

        provider.CoolingUntil = clock.GetUtcNow() + TimeSpan.FromSeconds(30);
        clock.Advance(TimeSpan.FromSeconds(1));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().HaveCount(1, "a cooling channel must not draw another Spotify call");
        handover
            .Calls.Should()
            .HaveCount(
                handoverCallsBeforeCooling,
                "the recovery handover must not run while cooling"
            );
        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Should()
            .HaveCount(
                1,
                "cooling must never publish a state change — it is not a real observation"
            );
    }

    /// <summary>The other half: once the cooldown deadline passes, polling resumes normally.</summary>
    [Fact]
    public async Task Polling_resumes_once_the_cooldown_deadline_passes()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus _,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink handover,
            RegisteredSpotifyStub provider
        ) = BuildWithProvider([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        provider.CoolingUntil = clock.GetUtcNow() + TimeSpan.FromSeconds(2);
        clock.Advance(TimeSpan.FromSeconds(1));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        music.Calls.Should().HaveCount(1, "still cooling");

        clock.Advance(TimeSpan.FromSeconds(4)); // past the deadline, and the 5 s playing cadence has elapsed
        // Natural progression over the elapsed 5s (1s + 4s) — keeps this a "nothing changed" observation so
        // the assertion below is purely about the poll/handover resuming, not about seek-drift detection.
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 6_000));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().HaveCount(2, "the cooldown cleared, so polling resumes");
        handover.Calls.Should().Contain(ChannelA.ToString());
    }

    /// <summary>
    /// The 429 story, as a test. A live channel with a SILENT player answered 204 "nothing playing" on every
    /// 1s tick, and on the hosted profile that idle traffic is spent out of the same app-wide Spotify budget a
    /// playing channel needs — 2348 of 3776 calls (62%) were 204 and 948 (25%) came back 429 on the deployed
    /// box, 2026-09-21. A watched-but-silent channel must therefore coast at the quiet cadence, not full speed.
    /// </summary>
    [Fact]
    public async Task A_watched_channel_with_nothing_playing_stops_burning_the_budget_every_tick()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus _,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: false, progressMs: 0));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        music.Calls.Should().HaveCount(1, "the first observation always happens");

        // Four 1s ticks that previously each cost a Spotify call.
        for (int tick = 0; tick < 4; tick++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        }

        music.Calls.Should().HaveCount(1, "a silent player is not worth a call every second");

        clock.Advance(TimeSpan.FromSeconds(1)); // 5s since the last poll — quiet cadence elapsed.
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().HaveCount(2, "it must still be polled, just five times less often");
    }

    /// <summary>A live, playing channel costs Spotify at most one safety poll every
    /// <c>PlayingSafetyPollInterval</c> (5 s) plus one poll at the predicted end of the track: 60 ticks
    /// of one second must land far under the 60 calls the old 1 s cadence spent (kitte's channel, 2026-10-05,
    /// was rate-limited for 2h18m by exactly that).</summary>
    [Fact]
    public async Task A_playing_channel_spends_at_most_thirteen_calls_a_minute()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus _,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        // 200 s track, 1 s in: no natural end inside the minute.
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        for (int tick = 0; tick < 60; tick++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            int elapsedMs = 1_000 + (tick + 1) * 1_000;
            music.SetResponse(
                ChannelA,
                NowPlayingState("Song A", isPlaying: true, progressMs: elapsedMs)
            );
            await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        }

        music.Calls.Should().HaveCount(13, "one baseline plus one safety poll every 5 s");
    }

    /// <summary>The "no more than 1 second of drift" promise for a natural track change: the poller predicts
    /// the track end from the last observed progress and polls on the tick it lands on, even though the
    /// safety cadence alone would not be due yet.</summary>
    [Fact]
    public async Task A_playing_channel_is_polled_on_the_tick_its_track_is_predicted_to_end()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus _,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA]);
        // 200 s track observed at 192 s: predicted end 8 s away, between the 5 s and 10 s safety polls.
        music.SetResponse(
            ChannelA,
            NowPlayingState("Song A", isPlaying: true, progressMs: 192_000)
        );

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        List<int> callsAtSecond = [];
        for (int tick = 1; tick <= 13; tick++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            int before = music.Calls.Count;
            music.SetResponse(
                ChannelA,
                NowPlayingState("Song A", isPlaying: true, progressMs: 192_000 + tick * 1_000)
            );
            await sut.PollAllChannelsOnceAsync(CancellationToken.None);
            if (music.Calls.Count > before)
                callsAtSecond.Add(tick);
        }

        // The predicted-end poll is a poll like any other: it resets the safety timer, so the next
        // safety poll lands 5 s after it, not 5 s after the previous safety poll.
        callsAtSecond
            .Should()
            .Equal([5, 8, 13], "safety at 5 s, predicted end at 8 s, safety 5 s after that poll");
    }

    /// <summary>Nobody live and nobody watching: the slowest tier, unchanged.</summary>
    [Fact]
    public async Task An_unwatched_channel_coasts_at_the_idle_cadence()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus _,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA], watched: false);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(30));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music
            .Calls.Should()
            .HaveCount(1, "offline with no viewer of the answer — 30s is not due yet");

        clock.Advance(TimeSpan.FromSeconds(30)); // 60s total.
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().HaveCount(2);
    }

    /// <summary>A channel the registry has not seen yet sits at the quiet cadence, not full speed: after a
    /// restart EVERY channel is briefly unknown, and defaulting those to 1s put the whole fleet on the fast
    /// tier at exactly the moment the budget is most contended.</summary>
    [Fact]
    public async Task An_unregistered_channel_does_not_default_to_the_fastest_cadence()
    {
        (
            MusicStatePollingService sut,
            RecordingEventBus _,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _
        ) = Build([ChannelA], watched: null);
        music.SetResponse(ChannelA, NowPlayingState("Song A", isPlaying: true, progressMs: 1_000));

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromSeconds(1));
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().HaveCount(1, "an unknown channel must not hold a full 1s share");

        clock.Advance(TimeSpan.FromSeconds(4)); // 5s since the last poll.
        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        music.Calls.Should().HaveCount(2, "but it is still observed promptly");
    }

    /// <summary>The Spotify poll goes to the engine as a track (with its position), and the event it publishes
    /// says so, so the reconciler does not report it again. A YouTube result is not Spotify's to observe.</summary>
    [Fact]
    public async Task A_spotify_poll_is_fed_to_the_engine_and_marked_while_a_youtube_result_is_not()
    {
        IEngineFeed feed = Substitute.For<IEngineFeed>();
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider _,
            RecordingInputSink _,
            RegisteredSpotifyStub _
        ) = BuildWithProvider([ChannelA, ChannelB], engineFeed: feed);
        music.SetResponse(
            ChannelA,
            NowPlayingState(
                "Song A",
                isPlaying: true,
                progressMs: 7_000,
                trackUri: "spotify:track:a"
            )
        );
        music.SetResponse(
            ChannelB,
            NowPlayingState("Song B", isPlaying: true, progressMs: 1_000, trackUri: "yt:b") with
            {
                Provider = "youtube",
            }
        );

        await sut.PollAllChannelsOnceAsync(CancellationToken.None);

        TrackInfo fed = feed.ReceivedCalls()
            .Where(call => call.GetMethodInfo().Name == nameof(IEngineFeed.ObservePollAsync))
            .Select(call => (call.GetArguments()[0], call.GetArguments()[1]))
            .Should()
            .ContainSingle(call => (Guid)call.Item1! == ChannelA)
            .Subject.Item2.Should()
            .BeOfType<TrackInfo>()
            .Subject;
        fed.TrackUri.Should().Be("spotify:track:a");
        fed.ProgressMs.Should().Be(7_000);
        fed.IsPlaying.Should().BeTrue();
        feed.ReceivedCalls()
            .Should()
            .HaveCount(1, "the YouTube channel is not given to the Spotify engine");
        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Single(e => e.BroadcasterId == ChannelA)
            .FedToEngine.Should()
            .BeTrue();
        bus.Published.OfType<PlaybackStateChangedEvent>()
            .Single(e => e.BroadcasterId == ChannelB)
            .FedToEngine.Should()
            .BeFalse();
    }

    private static ChannelContext Context(Guid channelId, bool isLive) =>
        new()
        {
            BroadcasterId = channelId,
            TwitchChannelId = channelId.ToString("N"),
            ChannelName = "poller-test",
            IsLive = isLive,
        };

    private static NowPlaying NowPlayingState(
        string trackName,
        bool isPlaying,
        int progressMs,
        int volumePercent = 100,
        bool canSkipNext = true,
        string? requestedBy = null,
        string? trackUri = null
    ) =>
        new(
            trackName,
            "Artist",
            "Album",
            null,
            200_000,
            progressMs,
            isPlaying,
            volumePercent,
            requestedBy,
            "spotify",
            TrackUri: trackUri,
            CanSkipNext: canSkipNext
        );

    /// <summary>A scope factory whose every scope resolves the shared test <see cref="IApplicationDbContext"/>,
    /// <see cref="IMusicService"/>, the registered <see cref="IMusicProvider"/> set, and the
    /// <see cref="IPlaybackInputSink"/> the poller sends RequestAdded on each tick to un-stick a song-request queue
    /// whose earlier start could not land (the provider set supplies the integration names whose connections
    /// count as "music-connected").</summary>
    private sealed class PollerScopeFactory(
        IApplicationDbContext db,
        IMusicService musicService,
        RegisteredSpotifyStub? provider = null,
        RecordingInputSink? handover = null,
        IActiveInstanceGate? instanceGate = null,
        IPlaybackStateReader? playbackState = null,
        SongRequestQueueStore? queues = null,
        IPlayOnceResumeTracker? resumeTracker = null
    ) : IServiceScopeFactory
    {
        public RecordingInputSink Handover { get; } = handover ?? new RecordingInputSink();

        /// <summary>The app-wide song-request queues the poller reads to find channels with waiting requests.</summary>
        public SongRequestQueueStore Queues { get; } = queues ?? new();
        private readonly RegisteredSpotifyStub _provider = provider ?? new RegisteredSpotifyStub();

        public IServiceScope CreateScope() =>
            new Scope(
                db,
                musicService,
                Handover,
                _provider,
                instanceGate,
                Queues,
                playbackState,
                resumeTracker
            );

        private sealed class Scope(
            IApplicationDbContext db,
            IMusicService musicService,
            IPlaybackInputSink handover,
            RegisteredSpotifyStub provider,
            IActiveInstanceGate? instanceGate,
            ISongRequestQueueStore queues,
            IPlaybackStateReader? playbackState,
            IPlayOnceResumeTracker? resumeTracker
        ) : IServiceScope, IServiceProvider
        {
            public IServiceProvider ServiceProvider => this;

            public object? GetService(Type serviceType)
            {
                if (serviceType == typeof(IPlayOnceResumeTracker))
                    return resumeTracker;
                if (serviceType == typeof(IPlaybackStateReader))
                    return playbackState;
                if (serviceType == typeof(IActiveInstanceGate))
                    return instanceGate;
                if (serviceType == typeof(ISongRequestQueueStore))
                    return queues;
                if (serviceType == typeof(IApplicationDbContext))
                    return db;
                if (serviceType == typeof(IMusicService))
                    return musicService;
                if (serviceType == typeof(IPlaybackInputSink))
                    return handover;
                if (serviceType == typeof(IEnumerable<IMusicProvider>))
                    return new List<IMusicProvider> { provider };
                return null;
            }

            public void Dispose() { }
        }
    }

    /// <summary>Records every input the poller sent to the playback director, instead of driving an engine.</summary>
    internal sealed class RecordingInputSink : IPlaybackInputSink
    {
        public List<(Guid ChannelId, PlaybackInput Input)> Sent { get; } = [];

        /// <summary>The channels the poller asked to un-stick: one entry per RequestAdded input sent.</summary>
        public List<string> Calls =>
            Sent.Where(s => s.Input is RequestAdded).Select(s => s.ChannelId.ToString()).ToList();

        public Task<PlaybackInputOutcome> SendAsync(
            Guid broadcasterId,
            PlaybackInput input,
            CancellationToken ct = default
        )
        {
            Sent.Add((broadcasterId, input));
            return Task.FromResult(PlaybackInputOutcome.Applied);
        }
    }

    /// <summary>Registration stub matching the tests' seeded Service(Name="spotify") rows. The poller only
    /// reads <see cref="IMusicProvider.Provider"/>; every other member is unreachable from it.</summary>
    private sealed class RegisteredSpotifyStub : IMusicProvider
    {
        /// <summary>When set, <see cref="TryGetCoolingUntil"/> reports the channel cooling until this
        /// deadline — lets a test drive the poller's cooldown-skip path without a real Spotify 429.</summary>
        public DateTimeOffset? CoolingUntil { get; set; }

        /// <summary>The registry key; "youtube" with <see cref="Keyless"/> stands in for the YouTube provider
        /// running on the app-level API key alone.</summary>
        public string Name { get; init; } = "spotify";

        /// <summary>What <see cref="WorksWithoutConnectionAsync"/> answers — true models a provider that serves
        /// channels with no connection of their own.</summary>
        public bool Keyless { get; init; }

        public string Provider => Name;

        public Task<bool> WorksWithoutConnectionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Keyless);

        public MusicProviderCapabilities Capabilities =>
            MusicProviderCapabilities.NowPlaying | MusicProviderCapabilities.PlaybackControl;

        public bool TryGetCoolingUntil(Guid broadcasterId, out DateTimeOffset until)
        {
            if (CoolingUntil is { } deadline)
            {
                until = deadline;
                return true;
            }
            until = default;
            return false;
        }

        public Task PlayAsync(Guid broadcasterId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task PauseAsync(Guid broadcasterId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task SkipAsync(Guid broadcasterId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task PreviousAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task SetVolumeAsync(
            Guid broadcasterId,
            int volumePercent,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task SeekAsync(
            Guid broadcasterId,
            int positionSeconds,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task SetShuffleAsync(
            Guid broadcasterId,
            bool enabled,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task SetRepeatAsync(
            Guid broadcasterId,
            MusicRepeatMode mode,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicDeviceInfo>> GetDevicesAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task TransferPlaybackAsync(
            Guid broadcasterId,
            string deviceId,
            bool play,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<TrackInfo?> GetCurrentTrackAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken = default,
            bool isBackgroundPoll = false
        ) => throw new NotSupportedException();

        public Task<string?> GetEmbeddedPlaybackTokenAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<(
            IReadOnlyList<TrackInfo> Tracks,
            MusicProviderFailureReason Failure
        )> SearchAsync(
            Guid broadcasterId,
            string query,
            int maxResults = 5,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<(TrackInfo? Track, MusicProviderFailureReason Failure)> ResolveTrackAsync(
            Guid broadcasterId,
            string uriOrId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<bool> AddToQueueAsync(
            Guid broadcasterId,
            string trackUri,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<TrackInfo>?> GetQueueAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        /// <summary>What the forecast's queue read answers; null models a failed read.</summary>
        public IReadOnlyList<TrackInfo>? Queue { get; set; }

        /// <summary>When true, the forecast's queue read throws like a provider timeout.</summary>
        public bool QueueThrows { get; set; }

        /// <summary>Every forecast queue read: the channel and whether it drew from the background budget.</summary>
        public List<(Guid ChannelId, bool IsBackgroundPoll)> QueueReads { get; } = [];

        public Task<IReadOnlyList<TrackInfo>?> GetQueueAsync(
            Guid broadcasterId,
            CancellationToken cancellationToken,
            bool isBackgroundPoll
        )
        {
            QueueReads.Add((broadcasterId, isBackgroundPoll));
            if (QueueThrows)
                throw new TaskCanceledException("queue read timed out");
            return Task.FromResult(Queue);
        }
    }

    /// <summary>Hand-rolled <see cref="IMusicService"/> test double. Only <see cref="GetNowPlayingAsync"/> is
    /// reachable by the poller; every other member throws since the poller never calls it.</summary>
    private sealed class FakeMusicService : IMusicService
    {
        private readonly Dictionary<Guid, NowPlaying?> _responses = new();
        private readonly HashSet<Guid> _throwing = [];
        private readonly HashSet<Guid> _timingOut = [];

        public List<Guid> Calls { get; } = [];

        public void SetResponse(Guid broadcasterId, NowPlaying? nowPlaying) =>
            _responses[broadcasterId] = nowPlaying;

        private readonly Dictionary<Guid, NowPlaying?> _heard = new();

        /// <summary>What a reader (not the background poll) gets: the song that is heard.</summary>
        public void SetHeard(Guid broadcasterId, NowPlaying? nowPlaying) =>
            _heard[broadcasterId] = nowPlaying;

        public void SetThrows(Guid broadcasterId) => _throwing.Add(broadcasterId);

        private readonly HashSet<Guid> _badJson = [];

        /// <summary>A provider reply the bot cannot read, the way Spotify's null progress_ms threw live.</summary>
        public void SetThrowsJson(Guid broadcasterId) => _badJson.Add(broadcasterId);

        /// <summary>Reproduces an HttpClient TIMEOUT, which surfaces as TaskCanceledException — a
        /// subclass of OperationCanceledException, and therefore the exact shape that escaped the
        /// old `ex is not OperationCanceledException` filter and stopped the whole host.</summary>
        public void SetThrowsTimeout(Guid broadcasterId) => _timingOut.Add(broadcasterId);

        public Task<NowPlaying?> GetNowPlayingAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default,
            bool isBackgroundPoll = false
        )
        {
            Guid channelId = Guid.Parse(broadcasterId);
            Calls.Add(channelId);

            if (_throwing.Contains(channelId))
                throw new InvalidOperationException($"Simulated provider failure for {channelId}.");

            if (_badJson.Contains(channelId))
                throw new System.Text.Json.JsonException(
                    "The JSON value could not be converted to System.Int32. Path: $.progress_ms"
                );

            if (_timingOut.Contains(channelId))
                throw new TaskCanceledException(
                    "The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing."
                );

            if (!isBackgroundPoll && _heard.TryGetValue(channelId, out NowPlaying? heard))
                return Task.FromResult(heard);

            return Task.FromResult(
                _responses.TryGetValue(channelId, out NowPlaying? np) ? np : null
            );
        }

        public Task<bool?> TryGetCachedIsPlayingAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicTrack>> SearchAsync(
            string broadcasterId,
            string query,
            int maxResults = 5,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> PlayAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> PauseAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> SkipAsync(
            string broadcasterId,
            string skippedByUserId,
            string? skippedByPlatform = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> PreviousAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        // The poller never calls this member (see class summary) — stubbed only to satisfy
        // IMusicService, same as every other unreachable member on this fake.
        public Task<Result> PlayTrackOnceAsync(
            string broadcasterId,
            string trackUri,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public IReadOnlyList<SongRequestQueueSnapshotItem> SnapshotQueue(string broadcasterId) =>
            throw new NotSupportedException();

        public Task<MusicQueue> GetQueueAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> AddToQueueAsync(
            string broadcasterId,
            string trackUri,
            string? requestedBy = null,
            CancellationToken cancellationToken = default,
            string? requesterUserId = null
        ) => throw new NotSupportedException();

        public Task<Result<MusicTrack>> RequestTrackAsync(
            string broadcasterId,
            string query,
            string? requestedBy = null,
            int? requesterRoleLevel = null,
            CancellationToken cancellationToken = default,
            string? requesterUserId = null,
            string requesterPlatform = "twitch"
        ) => throw new NotSupportedException();

        public Task<Result<MusicTrack>> AdmitPermittedRequestAsync(
            string broadcasterId,
            string requestedBy,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<bool> PromoteToTopAsync(
            string broadcasterId,
            int position,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> MoveAsync(
            string broadcasterId,
            int fromPosition,
            int toPosition,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<BlockedTrackDto>> BanQueuedTrackAsync(
            string broadcasterId,
            int position,
            string? blockedByUserId = null,
            string? reason = null,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<MusicTrack>> FindTrackByLinkAsync(
            string broadcasterId,
            string link,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<string?> GetActiveProviderKeyAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<string?> GetActiveProviderAuthStatusAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> SetVolumeAsync(
            string broadcasterId,
            int volume,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<bool> RemoveFromQueueAsync(
            string broadcasterId,
            int position,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<int> RemoveAllFromPersonAsync(
            Guid personId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<int> RemoveAllFromRequesterAsync(
            string broadcasterId,
            string requestedBy,
            CancellationToken cancellationToken = default,
            string? askedOnPlatform = null
        ) => throw new NotSupportedException();

        public Task<int> RemoveRequestsOfAsync(
            string broadcasterId,
            SongRequester requester,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Guid?> FindRequesterAsync(
            string platform,
            string platformUserId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<RequestRetraction> RetractRequestAsync(
            string broadcasterId,
            int position,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> SeekAsync(
            string broadcasterId,
            int positionMs,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> SetShuffleAsync(
            string broadcasterId,
            bool enabled,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> SetRepeatAsync(
            string broadcasterId,
            string mode,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result> TransferPlaybackAsync(
            string broadcasterId,
            string deviceId,
            bool play = false,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicDeviceDto>> GetDevicesAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IReadOnlyList<MusicPlaylistDto>> GetPlaylistsAsync(
            string broadcasterId,
            int offset = 0,
            int limit = 20,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<bool> PlayContextAsync(
            string broadcasterId,
            string contextUri,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<string>> GetEmbeddedPlaybackTokenAsync(
            string broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }
}
