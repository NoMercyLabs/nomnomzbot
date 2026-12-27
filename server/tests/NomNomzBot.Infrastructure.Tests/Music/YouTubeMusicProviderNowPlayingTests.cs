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
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.Playback;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Proves what <see cref="YouTubeMusicProvider.GetCurrentTrackAsync"/> delivers as now-playing: every
/// <see cref="TrackInfo"/> field for a fresh player report, for a pushed track the player has not answered
/// for yet, for a video the provider never pushed, and null for a stale report.
/// </summary>
public sealed class YouTubeMusicProviderNowPlayingTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192a000-0000-7000-8000-0000000f7002");
    private static readonly Guid WidgetId = Guid.Parse("0192a000-0000-7000-8000-0000000f7003");

    private const string VideoId = "dQw4w9WgXcQ";
    private const string OtherVideoId = "9bZkp7q19f0";

    private readonly FakeTimeProvider _clock = new();
    private readonly YouTubePlayerStateStore _store;
    private readonly YouTubeMusicProvider _provider;

    public YouTubeMusicProviderNowPlayingTests()
    {
        _store = new(_clock);
        _provider = YouTubeProviderFactory.Create(playerState: _store);
    }

    private static YouTubeQueuedTrack Pushed() =>
        new(
            VideoId,
            "Never Gonna Give You Up",
            "Rick Astley",
            DurationMs: 213_000,
            ThumbnailUrl: "https://i.ytimg.com/vi/dQw4w9WgXcQ/maxres.jpg"
        );

    [Fact]
    public async Task A_fresh_playing_report_for_a_pushed_track_fills_every_field()
    {
        _store.MarkPushed(ChannelId, Pushed());
        _store.Report(ChannelId, WidgetId, VideoId, YouTubePlayerState.Playing, 42_000);

        TrackInfo? track = await _provider.GetCurrentTrackAsync(ChannelId);

        track.Should().NotBeNull();
        track!.TrackName.Should().Be("Never Gonna Give You Up");
        track.Artist.Should().Be("Rick Astley");
        track.Album.Should().BeEmpty();
        track.DurationMs.Should().Be(213_000);
        track.AlbumArtUrl.Should().Be("https://i.ytimg.com/vi/dQw4w9WgXcQ/maxres.jpg");
        track.TrackUri.Should().Be($"https://www.youtube.com/watch?v={VideoId}");
        track.Provider.Should().Be("youtube");
        track.ProviderTrackId.Should().Be(VideoId);
        track.IsPlaying.Should().BeTrue();
        track.ProgressMs.Should().Be(42_000);
        track.CanSkipPrevious.Should().BeFalse();
        track.CanSetShuffle.Should().BeFalse();
        track.CanSetRepeat.Should().BeFalse();
    }

    // An ease and a volume step start from this level; without it a YouTube volume change jumps.
    [Fact]
    public async Task The_current_track_carries_the_volume_the_streamer_last_chose()
    {
        IOwnerVolumeStore chosen = Substitute.For<IOwnerVolumeStore>();
        chosen.LoadAsync(ChannelId, Arg.Any<CancellationToken>()).Returns(35);
        YouTubeMusicProvider provider = YouTubeProviderFactory.Create(
            playerState: _store,
            ownerVolume: chosen
        );
        _store.MarkPushed(ChannelId, Pushed());

        TrackInfo? track = await provider.GetCurrentTrackAsync(ChannelId);

        track!.VolumePercent.Should().Be(35);
    }

    [Fact]
    public async Task A_fresh_paused_report_is_not_playing_and_keeps_its_progress()
    {
        _store.MarkPushed(ChannelId, Pushed());
        _store.Report(ChannelId, WidgetId, VideoId, YouTubePlayerState.Paused, 10_000);

        TrackInfo? track = await _provider.GetCurrentTrackAsync(ChannelId);

        track.Should().NotBeNull();
        track!.IsPlaying.Should().BeFalse();
        track.ProgressMs.Should().Be(10_000);
        track.TrackName.Should().Be("Never Gonna Give You Up");
    }

    [Fact]
    public async Task A_pushed_track_the_player_has_not_answered_for_is_current_and_playing_from_zero()
    {
        _store.MarkPushed(ChannelId, Pushed());

        TrackInfo? track = await _provider.GetCurrentTrackAsync(ChannelId);

        track.Should().NotBeNull();
        track!.TrackName.Should().Be("Never Gonna Give You Up");
        track.Artist.Should().Be("Rick Astley");
        track.DurationMs.Should().Be(213_000);
        track.AlbumArtUrl.Should().Be("https://i.ytimg.com/vi/dQw4w9WgXcQ/maxres.jpg");
        track.TrackUri.Should().Be($"https://www.youtube.com/watch?v={VideoId}");
        track.Provider.Should().Be("youtube");
        track.ProviderTrackId.Should().Be(VideoId);
        track.IsPlaying.Should().BeTrue();
        track.ProgressMs.Should().Be(0);
    }

    [Fact]
    public async Task A_pending_push_ignores_the_progress_of_the_old_video_still_in_the_report()
    {
        _store.Report(ChannelId, WidgetId, OtherVideoId, YouTubePlayerState.Playing, 99_000);
        _store.MarkPushed(ChannelId, Pushed());

        TrackInfo? track = await _provider.GetCurrentTrackAsync(ChannelId);

        track.Should().NotBeNull();
        track!.ProviderTrackId.Should().Be(VideoId);
        track.ProgressMs.Should().Be(0);
    }

    [Fact]
    public async Task A_fresh_report_for_a_video_never_pushed_still_carries_a_thumbnail_and_the_report_fields()
    {
        _store.Report(ChannelId, WidgetId, OtherVideoId, YouTubePlayerState.Playing, 7_000);

        TrackInfo? track = await _provider.GetCurrentTrackAsync(ChannelId);

        track.Should().NotBeNull();
        track!.ProviderTrackId.Should().Be(OtherVideoId);
        track.TrackUri.Should().Be($"https://www.youtube.com/watch?v={OtherVideoId}");
        track.Provider.Should().Be("youtube");
        track.AlbumArtUrl.Should().Be($"https://i.ytimg.com/vi/{OtherVideoId}/hqdefault.jpg");
        track.IsPlaying.Should().BeTrue();
        track.ProgressMs.Should().Be(7_000);
        track.DurationMs.Should().Be(0);
    }

    [Fact]
    public async Task A_stale_report_returns_null()
    {
        _store.Report(ChannelId, WidgetId, VideoId, YouTubePlayerState.Playing, 1_000);
        _clock.Advance(YouTubePlayerStateStore.Staleness + TimeSpan.FromSeconds(1));

        TrackInfo? track = await _provider.GetCurrentTrackAsync(ChannelId);

        track.Should().BeNull();
    }

    [Fact]
    public async Task An_ended_report_returns_null()
    {
        _store.Report(ChannelId, WidgetId, VideoId, YouTubePlayerState.Ended, 213_000);

        TrackInfo? track = await _provider.GetCurrentTrackAsync(ChannelId);

        track.Should().BeNull();
    }
}
