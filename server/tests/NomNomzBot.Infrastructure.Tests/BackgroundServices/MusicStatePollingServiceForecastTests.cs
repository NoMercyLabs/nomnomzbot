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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.BackgroundServices;

/// <summary>
/// The song-change forecast. About 3 s before the playing song ends, the poller reads Spotify's queue once;
/// at the predicted end it publishes <see cref="SongChangeForecastEvent"/> with the next song, so the
/// now-playing displays change on time. Every scenario plays song A from 193 s of 200 s at t0, so it ends at
/// t0+7 s: the queue read lands on the t0+4 s tick, the 5 s safety poll at t0+5 s, and the forecast at t0+7 s.
/// </summary>
public sealed partial class MusicStatePollingServiceTests
{
    private const string UriA = "spotify:track:a";
    private const string UriB = "spotify:track:b";
    private const string UriC = "spotify:track:c";
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset PredictedEnd = T0.AddSeconds(7);

    [Fact]
    public async Task The_forecast_is_published_at_the_predicted_end_with_the_queued_song()
    {
        ForecastRig rig = BuildForecastRig();

        await rig.PlayUntilQueueReadAsync();
        rig.Provider.QueueReads.Should()
            .Equal([(ChannelA, true)], "one read from the background budget, 3 s before the end");

        await rig.SafetyPollAsync(Song("Song A", UriA, 198_000));
        await rig.TickAsync();
        rig.Forecasts.Should().BeEmpty("nothing is sent before the predicted end");

        rig.Music.SetResponse(ChannelA, Song("Song B", UriB, 0));
        await rig.TickAsync();

        SongChangeForecastEvent forecast = rig.Forecasts.Should().ContainSingle().Subject;
        forecast.BroadcasterId.Should().Be(ChannelA);
        forecast.TrackName.Should().Be("Song B");
        forecast.TrackUri.Should().Be(UriB);
        forecast.Artist.Should().Be("Next Artist");
        forecast.Album.Should().Be("Next Album");
        forecast.AlbumArtUrl.Should().Be("https://img.example/b.jpg");
        forecast.DurationMs.Should().Be(180_000);
        forecast.Provider.Should().Be("spotify");
        forecast.ArtistId.Should().Be("artist-b");
        forecast.StartsAt.Should().Be(PredictedEnd);
        rig.Provider.QueueReads.Should()
            .HaveCount(1, "the safety poll never reads the queue again");
    }

    [Fact]
    public async Task The_confirmed_change_still_fires_exactly_once_after_the_forecast()
    {
        ForecastRig rig = BuildForecastRig();
        await rig.PlayToTheEndAsync(Song("Song A", UriA, 198_000), Song("Song B", UriB, 0));

        List<IDomainEvent> published = [.. rig.Bus.Published];
        int forecastAt = published.FindIndex(e => e is SongChangeForecastEvent);
        int confirmedAt = published.FindIndex(e =>
            e is PlaybackStateChangedEvent { TrackUri: UriB }
        );
        forecastAt.Should().BeGreaterThanOrEqualTo(0);
        confirmedAt.Should().BeGreaterThan(forecastAt, "the poll confirms after the forecast");
        published
            .OfType<PlaybackStateChangedEvent>()
            .Count(e => e.TrackUri == UriB)
            .Should()
            .Be(1, "the forecast never publishes a playback state of its own");
        published.OfType<TrackChangedEvent>().Should().ContainSingle(e => e.TrackUri == UriB);
    }

    [Fact]
    public async Task A_wrong_forecast_is_corrected_by_the_confirming_poll()
    {
        ForecastRig rig = BuildForecastRig();
        await rig.PlayToTheEndAsync(Song("Song A", UriA, 198_000), Song("Song C", UriC, 0));

        rig.Forecasts.Should().ContainSingle(e => e.TrackUri == UriB);
        rig.Bus.Published.OfType<PlaybackStateChangedEvent>()
            .Last()
            .TrackUri.Should()
            .Be(UriC, "the song that really plays replaces the forecast at the end poll");
    }

    [Fact]
    public async Task A_pause_before_the_end_cancels_the_forecast()
    {
        ForecastRig rig = BuildForecastRig();
        await rig.PlayToTheEndAsync(
            Song("Song A", UriA, 198_000, isPlaying: false),
            Song("Song A", UriA, 198_000, isPlaying: false)
        );

        rig.Forecasts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_skip_before_the_end_cancels_the_forecast()
    {
        ForecastRig rig = BuildForecastRig();
        await rig.PlayToTheEndAsync(Song("Song C", UriC, 1_000), Song("Song C", UriC, 3_000));

        rig.Forecasts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_seek_before_the_end_cancels_the_forecast()
    {
        ForecastRig rig = BuildForecastRig();
        await rig.PlayToTheEndAsync(Song("Song A", UriA, 100_000), Song("Song A", UriA, 102_000));

        rig.Forecasts.Should().BeEmpty();
    }

    [Fact]
    public async Task Repeat_one_never_reads_the_queue_or_forecasts()
    {
        ForecastRig rig = BuildForecastRig(repeat: MusicRepeatMode.Track);
        await rig.PlayToTheEndAsync(
            Song("Song A", UriA, 198_000, repeat: MusicRepeatMode.Track),
            Song("Song A", UriA, 0, repeat: MusicRepeatMode.Track)
        );

        rig.Provider.QueueReads.Should().BeEmpty();
        rig.Forecasts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_waiting_song_request_means_no_forecast()
    {
        ForecastRig rig = BuildForecastRig();
        rig.Queues.GetOrCreate(ChannelA.ToString()).Enqueue("viewer1", Request());
        await rig.PlayToTheEndAsync(Song("Song A", UriA, 198_000), Song("Request", UriC, 0));

        rig.Provider.QueueReads.Should().BeEmpty();
        rig.Forecasts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_request_handed_to_the_player_means_no_forecast()
    {
        ForecastRig rig = BuildForecastRig();
        rig.Queues.SetInFlight(ChannelA.ToString(), Request());
        await rig.PlayToTheEndAsync(Song("Song A", UriA, 198_000), Song("Request", UriC, 0));

        rig.Forecasts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_request_added_after_the_queue_read_cancels_the_forecast()
    {
        ForecastRig rig = BuildForecastRig();
        await rig.PlayUntilQueueReadAsync();
        rig.Provider.QueueReads.Should().HaveCount(1);

        rig.Queues.GetOrCreate(ChannelA.ToString()).Enqueue("viewer1", Request());
        await rig.SafetyPollAsync(Song("Song A", UriA, 198_000));
        await rig.TickAsync();
        rig.Music.SetResponse(ChannelA, Song("Request", UriC, 0));
        await rig.TickAsync();

        rig.Forecasts.Should().BeEmpty("the request plays next, not the Spotify queue");
    }

    [Fact]
    public async Task A_pending_play_once_resume_means_no_forecast()
    {
        IPlayOnceResumeTracker resume = Substitute.For<IPlayOnceResumeTracker>();
        resume.TryPeek(default, out _).ReturnsForAnyArgs(true);
        ForecastRig rig = BuildForecastRig(resume: resume);
        await rig.PlayToTheEndAsync(Song("Song A", UriA, 198_000), Song("Resumed", UriC, 0));

        rig.Provider.QueueReads.Should().BeEmpty();
        rig.Forecasts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_youtube_song_never_reads_the_spotify_queue()
    {
        ForecastRig rig = BuildForecastRig(provider: "youtube");
        await rig.PlayToTheEndAsync(
            Song("Song A", UriA, 198_000, provider: "youtube"),
            Song("Song B", UriB, 0, provider: "youtube")
        );

        rig.Provider.QueueReads.Should().BeEmpty();
        rig.Forecasts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_queue_read_sends_nothing_and_never_backs_off_the_poll()
    {
        ForecastRig rig = BuildForecastRig();
        rig.Provider.QueueThrows = true;
        await rig.PlayToTheEndAsync(Song("Song A", UriA, 198_000), Song("Song B", UriB, 0));

        rig.Provider.QueueReads.Should().HaveCount(1, "a failed read is not retried every tick");
        rig.Forecasts.Should().BeEmpty();
        rig.Bus.Published.OfType<PlaybackStateChangedEvent>()
            .Should()
            .ContainSingle(e => e.TrackUri == UriB, "the end poll still runs, with no backoff");
    }

    [Fact]
    public async Task An_empty_queue_sends_nothing()
    {
        ForecastRig rig = BuildForecastRig();
        rig.Provider.Queue = [];
        await rig.PlayToTheEndAsync(Song("Song A", UriA, 198_000), Song("Song B", UriB, 0));

        rig.Forecasts.Should().BeEmpty();
        rig.Bus.Published.OfType<PlaybackStateChangedEvent>()
            .Should()
            .ContainSingle(e => e.TrackUri == UriB);
    }

    private static ForecastRig BuildForecastRig(
        IPlayOnceResumeTracker? resume = null,
        MusicRepeatMode repeat = MusicRepeatMode.Off,
        string provider = "spotify"
    )
    {
        SongRequestQueueStore queues = new();
        (
            MusicStatePollingService sut,
            RecordingEventBus bus,
            FakeMusicService music,
            FakeTimeProvider clock,
            RecordingInputSink _,
            RegisteredSpotifyStub spotify
        ) = BuildWithProvider([ChannelA], queues: queues, resumeTracker: resume);
        spotify.Queue = [Queued("Song B", UriB), Queued("Song C", UriC)];
        music.SetResponse(
            ChannelA,
            Song("Song A", UriA, 193_000, repeat: repeat, provider: provider)
        );
        return new(sut, bus, music, clock, spotify, queues);
    }

    private static NowPlaying Song(
        string name,
        string uri,
        int progressMs,
        bool isPlaying = true,
        MusicRepeatMode repeat = MusicRepeatMode.Off,
        string provider = "spotify"
    ) =>
        NowPlayingState(name, isPlaying, progressMs, trackUri: uri) with
        {
            RepeatMode = repeat,
            Provider = provider,
        };

    private static TrackInfo Queued(string name, string uri) =>
        new()
        {
            TrackName = name,
            Artist = "Next Artist",
            Album = "Next Album",
            TrackUri = uri,
            AlbumArtUrl = $"https://img.example/{uri[^1]}.jpg",
            DurationMs = 180_000,
            Provider = "spotify",
            ArtistId = $"artist-{uri[^1]}",
        };

    private static SongRequestEntry Request() =>
        new(UriC, "Request", "Viewer Artist", null, 180_000, "viewer1", 0, null, "K7QM");

    private sealed record ForecastRig(
        MusicStatePollingService Sut,
        RecordingEventBus Bus,
        FakeMusicService Music,
        FakeTimeProvider Clock,
        RegisteredSpotifyStub Provider,
        SongRequestQueueStore Queues
    )
    {
        public List<SongChangeForecastEvent> Forecasts =>
            [.. Bus.Published.OfType<SongChangeForecastEvent>()];

        /// <summary>One poller tick, one second after the last.</summary>
        public async Task TickAsync()
        {
            Clock.Advance(TimeSpan.FromSeconds(1));
            await Sut.PollAllChannelsOnceAsync(CancellationToken.None);
        }

        /// <summary>The first poll at t0, then the ticks up to t0+4 s, where the queue read lands.</summary>
        public async Task PlayUntilQueueReadAsync()
        {
            await Sut.PollAllChannelsOnceAsync(CancellationToken.None);
            for (int second = 1; second <= 4; second++)
                await TickAsync();
        }

        /// <summary>The t0+5 s safety poll, answering <paramref name="state"/>.</summary>
        public async Task SafetyPollAsync(NowPlaying state)
        {
            Music.SetResponse(ChannelA, state);
            await TickAsync();
        }

        /// <summary>The whole song: queue read, safety poll answering <paramref name="atSafetyPoll"/>, then the
        /// t0+7 s tick (forecast due) whose poll answers <paramref name="atEnd"/>, and one tick more.</summary>
        public async Task PlayToTheEndAsync(NowPlaying atSafetyPoll, NowPlaying atEnd)
        {
            await PlayUntilQueueReadAsync();
            await SafetyPollAsync(atSafetyPoll);
            await TickAsync();
            Music.SetResponse(ChannelA, atEnd);
            await TickAsync();
            await TickAsync();
        }
    }
}
