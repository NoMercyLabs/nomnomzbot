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

using System.Reflection;
using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Music;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Hubs;

/// <summary>
/// Who hears the song-change forecast. Only the now-playing displays do: the overlay now-playing widgets and the
/// dashboard music panel. Everything that acts on a song change (the request queue, play-once resume, the
/// retraction skip, chat and Stream Deck song.changed) waits for the confirmed playback change.
/// </summary>
public sealed class SongChangeForecastListenerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 1, 1, 0, 0, 7, TimeSpan.Zero);

    [Fact]
    public void Only_the_now_playing_displays_listen_to_the_forecast()
    {
        Type forecastHandler = typeof(IEventHandler<SongChangeForecastEvent>);
        Assembly[] assemblies =
        [
            typeof(WidgetNowPlayingHandler).Assembly,
            typeof(SongChangedProjector).Assembly,
            typeof(IPlayOnceResumeTracker).Assembly,
        ];

        List<string> listeners =
        [
            .. assemblies
                .SelectMany(a => a.GetTypes())
                .Where(t => t is { IsClass: true, IsAbstract: false })
                .Where(forecastHandler.IsAssignableFrom)
                .Select(t => t.Name)
                .Order(),
        ];

        listeners
            .Should()
            .Equal(
                nameof(PlaybackStateBroadcastHandler),
                nameof(WidgetMusicNowPlayingHandler),
                nameof(WidgetNowPlayingHandler)
            );
    }

    [Theory]
    [InlineData(typeof(SongChangedProjector))]
    [InlineData(typeof(SongRequestQueueReconciler))]
    [InlineData(typeof(PlayOnceResumeHandler))]
    [InlineData(typeof(SongRetractionSkipHandler))]
    [InlineData(typeof(NowPlayingBroadcastHandler))]
    public void A_consumer_that_acts_on_a_song_change_ignores_the_forecast(Type consumer)
    {
        consumer
            .Should()
            .Implement<IEventHandler<PlaybackStateChangedEvent>>("it acts on the confirmed change");
        typeof(IEventHandler<SongChangeForecastEvent>)
            .IsAssignableFrom(consumer)
            .Should()
            .BeFalse("a forecast can be wrong; only the confirmed change may act");
    }

    [Fact]
    public async Task The_forecast_reaches_the_now_playing_widget_as_the_next_song_from_zero()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        Guid widgetId = AddWidget(db, channel, "now_playing");
        await db.SaveChangesAsync();
        IMusicHistoryReader history = Substitute.For<IMusicHistoryReader>();

        IEventHandler<SongChangeForecastEvent> handler = new WidgetNowPlayingHandler(
            db,
            widgets,
            history
        );

        await handler.HandleAsync(Forecast(channel));

        WidgetEventDto sent = SentWidgetEvents(widgets).Should().ContainSingle().Subject;
        sent.WidgetId.Should().Be(widgetId.ToString());
        sent.EventType.Should().Be("now_playing");
        JsonElement json = JsonSerializer.SerializeToElement(sent.Data, OverlayWireJson.Options);
        json.GetProperty("isPlaying").GetBoolean().Should().BeTrue();
        json.GetProperty("track").GetString().Should().Be("Song B");
        json.GetProperty("artist").GetString().Should().Be("Artist B");
        json.GetProperty("artUrl").GetString().Should().Be("https://img.example/b.jpg");
        json.GetProperty("trackUri").GetString().Should().Be("spotify:track:b");
        json.GetProperty("durationMs").GetInt32().Should().Be(180_000);
        json.GetProperty("progressMs").GetInt32().Should().Be(0);
        json.GetProperty("observedAt").GetDateTimeOffset().Should().Be(StartsAt);
        json.GetProperty("requestedBy").ValueKind.Should().Be(JsonValueKind.Null);
        await history.DidNotReceiveWithAnyArgs().ResolveRequestersAsync(default!, default);
    }

    [Fact]
    public async Task The_forecast_reaches_music_now_playing_widgets_as_the_shape()
    {
        IWidgetNotifier widgets = Substitute.For<IWidgetNotifier>();
        await using WidgetTestDbContext db = WidgetTestDbContext.New();
        Guid channel = Guid.CreateVersion7();
        AddWidget(db, channel, NowPlayingShapeDto.EventName);
        await db.SaveChangesAsync();
        PlaybackItem playing = new(
            "item-a",
            "owner",
            EngineKind.Spotify,
            "spotify:track:a",
            "Song A",
            ["Artist A"],
            "https://img.example/a.jpg",
            200_000,
            "viewer1"
        );
        IPlaybackStateReader state = Substitute.For<IPlaybackStateReader>();
        state.StateOf(channel).Returns(PlaybackState.Playing(EngineKind.Spotify, playing));
        state.LevelOf(channel).Returns(new PlaybackLevel(40, false));

        IEventHandler<SongChangeForecastEvent> handler = new WidgetMusicNowPlayingHandler(
            db,
            widgets,
            state
        );

        await handler.HandleAsync(Forecast(channel));

        WidgetEventDto sent = SentWidgetEvents(widgets).Should().ContainSingle().Subject;
        NowPlayingShapeDto shape = sent.Data.Should().BeOfType<NowPlayingShapeDto>().Subject;
        shape.Title.Should().Be("Song B");
        shape.Artists.Should().Equal("Artist B");
        shape.ProgressMs.Should().Be(0);
        shape.IsPlaying.Should().BeTrue();
        shape.ItemId.Should().BeNull("the director's item is the song that ends, not the next one");
        shape.RequestedBy.Should().BeNull("the ending song's requester never rides the next song");
    }

    [Fact]
    public async Task The_forecast_reaches_the_dashboard_music_panel_marked_as_a_forecast()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        Guid channel = Guid.CreateVersion7();
        PlaybackStateBroadcastHandler handler = new(notifier);

        await handler.HandleAsync(Forecast(channel));

        await notifier
            .Received(1)
            .SendMusicStateAsync(
                channel.ToString(),
                Arg.Is<MusicStateDto>(dto =>
                    dto.IsForecast
                    && dto.IsPlaying
                    && dto.CurrentTrack != null
                    && dto.CurrentTrack.TrackName == "Song B"
                    && dto.CurrentTrack.TrackUri == "spotify:track:b"
                    && dto.CurrentTrack.ProgressMs == 0
                    && dto.CurrentTrack.ObservedAt == StartsAt.ToString("O")
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_confirmed_change_reaches_the_dashboard_music_panel_unmarked()
    {
        IDashboardNotifier notifier = Substitute.For<IDashboardNotifier>();
        Guid channel = Guid.CreateVersion7();
        PlaybackStateBroadcastHandler handler = new(notifier);

        await handler.HandleAsync(Forecast(channel).ToPlaybackState());

        await notifier
            .Received(1)
            .SendMusicStateAsync(
                channel.ToString(),
                Arg.Is<MusicStateDto>(dto =>
                    !dto.IsForecast && dto.CurrentTrack!.TrackUri == "spotify:track:b"
                ),
                Arg.Any<CancellationToken>()
            );
    }

    private static SongChangeForecastEvent Forecast(Guid channel) =>
        new()
        {
            BroadcasterId = channel,
            TrackName = "Song B",
            Artist = "Artist B",
            Album = "Album B",
            AlbumArtUrl = "https://img.example/b.jpg",
            DurationMs = 180_000,
            Provider = "spotify",
            TrackUri = "spotify:track:b",
            ArtistId = "artist-b",
            StartsAt = StartsAt,
        };

    private static Guid AddWidget(WidgetTestDbContext db, Guid channel, string subscription)
    {
        Guid id = Guid.NewGuid();
        db.Widgets.Add(
            new()
            {
                Id = id,
                BroadcasterId = channel,
                Name = "Now playing",
                IsEnabled = true,
                EventSubscriptions = [subscription],
            }
        );
        return id;
    }

    private static List<WidgetEventDto> SentWidgetEvents(IWidgetNotifier widgets) =>
        [
            .. widgets
                .ReceivedCalls()
                .Where(c => c.GetMethodInfo().Name == nameof(IWidgetNotifier.SendWidgetEventAsync))
                .Select(c => (WidgetEventDto)c.GetArguments()[2]!),
        ];
}
