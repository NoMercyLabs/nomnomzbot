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

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.BackgroundServices;

/// <summary>
/// The song-change forecast. Spotify has no live push for a song change, so the now-playing displays used to
/// change only when the poll at the predicted end confirmed it. About <see cref="ForecastLeadTime"/> before that
/// end the poller reads Spotify's queue once (from the background budget), and at the end it publishes
/// <see cref="SongChangeForecastEvent"/> with the next song. Only the now-playing displays listen; the
/// confirmed <see cref="PlaybackStateChangedEvent"/> still drives everything else and corrects a wrong forecast.
/// Nothing is forecast when the song repeats, when a song request or a play-once resume plays next, or when
/// the song was paused, skipped or seeked after the read.
/// </summary>
public sealed partial class MusicStatePollingService
{
    private const string SpotifyProvider = "spotify";
    private static readonly TimeSpan ForecastLeadTime = TimeSpan.FromSeconds(3);

    private readonly ConcurrentDictionary<Guid, ForecastBasis> _preparedForecasts = new();
    private readonly ConcurrentDictionary<Guid, ArmedForecast> _armedForecasts = new();
    private readonly ConcurrentDictionary<Guid, ITimer> _forecastTimers = new();

    /// <summary>Reads the next song once when the playing one ends within <see cref="ForecastLeadTime"/>, and
    /// arms the forecast for the predicted end. Never throws: a failed read only means no forecast.</summary>
    private async Task TryPrepareForecastAsync(
        Guid channelId,
        DateTimeOffset now,
        List<IMusicProvider> providers,
        ISongRequestQueueStore? queues,
        IPlayOnceResumeTracker? resume,
        CancellationToken cancellationToken
    )
    {
        if (
            CadenceFor(channelId) != PlayingSafetyPollInterval
            || !_lastState.TryGetValue(channelId, out ChannelPlaybackSnapshot? playing)
            || !IsForecastable(playing)
        )
            return;

        ForecastBasis basis = new(playing.TrackUri!, EndOf(playing));
        TimeSpan untilEnd = basis.EndsAt - now;
        if (untilEnd <= TimeSpan.Zero || untilEnd > ForecastLeadTime)
            return;
        if (
            _preparedForecasts.TryGetValue(channelId, out ForecastBasis? prepared)
            && prepared.Matches(playing)
        )
            return;

        _preparedForecasts[channelId] = basis;
        if (RequestIsNext(channelId, queues, resume))
            return;

        IMusicProvider? spotify = providers.FirstOrDefault(p => p.Provider == SpotifyProvider);
        if (spotify is null)
            return;

        TrackInfo? next = await ReadNextTrackAsync(spotify, channelId, cancellationToken);
        if (next is null || string.IsNullOrEmpty(next.TrackUri))
            return;

        Arm(channelId, new(basis, next));
    }

    private async Task<TrackInfo?> ReadNextTrackAsync(
        IMusicProvider spotify,
        Guid channelId,
        CancellationToken cancellationToken
    )
    {
        try
        {
            IReadOnlyList<TrackInfo>? queue = await spotify.GetQueueAsync(
                channelId,
                cancellationToken,
                isBackgroundPoll: true
            );

            return queue?.FirstOrDefault();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "Reading the Spotify queue for the song-change forecast failed for channel {ChannelId}.",
                channelId
            );

            return null;
        }
    }

    private void Arm(Guid channelId, ArmedForecast armed)
    {
        if (_forecastTimers.TryRemove(channelId, out ITimer? previous))
            previous.Dispose();

        TimeSpan dueIn = armed.Basis.EndsAt - _timeProvider.GetUtcNow();
        _armedForecasts[channelId] = armed;
        _forecastTimers[channelId] = _timeProvider.CreateTimer(
            _ => _ = _detached.RunNow(stopping => PublishForecastAsync(channelId, armed, stopping)),
            null,
            dueIn > TimeSpan.Zero ? dueIn : TimeSpan.Zero,
            Timeout.InfiniteTimeSpan
        );
    }

    /// <summary>Publishes the armed forecast if the same song still plays toward the same end and no request
    /// plays next. Never throws: it runs on a timer, outside the poll loop.</summary>
    private async Task PublishForecastAsync(
        Guid channelId,
        ArmedForecast armed,
        CancellationToken stopping
    )
    {
        try
        {
            if (!_armedForecasts.TryRemove(KeyValuePair.Create(channelId, armed)))
                return;
            if (
                !_lastState.TryGetValue(channelId, out ChannelPlaybackSnapshot? playing)
                || !IsForecastable(playing)
                || !armed.Basis.Matches(playing)
            )
                return;

            using IServiceScope scope = _scopeFactory.CreateScope();
            if (
                RequestIsNext(
                    channelId,
                    scope.ServiceProvider.GetService<ISongRequestQueueStore>(),
                    scope.ServiceProvider.GetService<IPlayOnceResumeTracker>()
                )
            )
                return;

            await _eventBus.PublishAsync(ToForecast(channelId, armed), stopping);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Publishing the song-change forecast failed for channel {ChannelId}.",
                channelId
            );
        }
    }

    private SongChangeForecastEvent ToForecast(Guid channelId, ArmedForecast armed) =>
        new()
        {
            BroadcasterId = channelId,
            OccurredAt = _timeProvider.GetUtcNow(),
            TrackName = armed.Next.TrackName,
            Artist = armed.Next.Artist,
            Album = armed.Next.Album,
            AlbumArtUrl = armed.Next.AlbumArtUrl,
            DurationMs = armed.Next.DurationMs,
            Provider = SpotifyProvider,
            TrackUri = armed.Next.TrackUri,
            ArtistId = armed.Next.ArtistId,
            StartsAt = armed.Basis.EndsAt,
        };

    /// <summary>Whether a song request, a request handed to the player, or a play-once resume plays next:
    /// then Spotify's own queue is not what plays, so nothing is forecast.</summary>
    private static bool RequestIsNext(
        Guid channelId,
        ISongRequestQueueStore? queues,
        IPlayOnceResumeTracker? resume
    )
    {
        string key = channelId.ToString();
        bool requestWaits =
            queues is not null
            && (
                queues.TryGet(key) is { IsEmpty: false }
                || queues.GetInFlight(key) is not null
                || queues.GetPlayingRequest(key) is not null
            );

        return requestWaits || (resume?.TryPeek(channelId, out _) ?? false);
    }

    private static bool IsForecastable(ChannelPlaybackSnapshot snapshot) =>
        snapshot
            is {
                IsPlaying: true,
                Provider: SpotifyProvider,
                DurationMs: > 0,
                RepeatMode: not MusicRepeatMode.Track
            }
        && !string.IsNullOrEmpty(snapshot.TrackUri);

    private static DateTimeOffset EndOf(ChannelPlaybackSnapshot snapshot) =>
        snapshot.ObservedAt + TimeSpan.FromMilliseconds(snapshot.DurationMs - snapshot.ProgressMs);

    private void DisposeForecastTimers()
    {
        foreach (ITimer timer in _forecastTimers.Values)
            timer.Dispose();
        _forecastTimers.Clear();
    }

    /// <summary>The song and predicted end a forecast was prepared for.</summary>
    private sealed record ForecastBasis(string TrackUri, DateTimeOffset EndsAt)
    {
        /// <summary>Whether this snapshot still plays the same song toward the same end, within seek tolerance.</summary>
        public bool Matches(ChannelPlaybackSnapshot snapshot) =>
            snapshot.TrackUri == TrackUri
            && Math.Abs((EndOf(snapshot) - EndsAt).TotalMilliseconds) <= SeekDriftToleranceMs;
    }

    /// <summary>A prepared forecast waiting for its timer.</summary>
    private sealed record ArmedForecast(ForecastBasis Basis, TrackInfo Next);
}
