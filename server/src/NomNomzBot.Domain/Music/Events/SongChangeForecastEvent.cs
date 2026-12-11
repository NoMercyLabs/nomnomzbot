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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Music.Events;

/// <summary>
/// The song that is about to play, sent at the moment the playing song is predicted to end, before a poll
/// confirms the change. Only the now-playing displays (overlay widget, dashboard music panel) listen to it.
/// Everything that acts on a song change waits for the confirmed <see cref="PlaybackStateChangedEvent"/>,
/// which also corrects a wrong forecast. Internal: never a script trigger.
/// </summary>
[Event(visibility: EventVisibility.Internal)]
public sealed class SongChangeForecastEvent : DomainEventBase
{
    /// <summary>The title of the next track.</summary>
    public required string TrackName { get; init; }

    /// <summary>The artist of the next track.</summary>
    public string? Artist { get; init; }

    /// <summary>The album of the next track.</summary>
    public string? Album { get; init; }

    /// <summary>A URL to the cover image of the next track.</summary>
    public string? AlbumArtUrl { get; init; }

    /// <summary>How long the next track is, in milliseconds.</summary>
    public int DurationMs { get; init; }

    /// <summary>The music service that will play the next track.</summary>
    public required string Provider { get; init; }

    /// <summary>The id of the next track at the music service.</summary>
    public required string TrackUri { get; init; }

    /// <summary>The id of the artist at the music service.</summary>
    public string? ArtistId { get; init; }

    /// <summary>When the next track is predicted to start: its position anchor at 0 ms.</summary>
    public DateTimeOffset StartsAt { get; init; }

    /// <summary>The forecast as the playback state a now-playing display shows: playing from 0 ms at
    /// <see cref="StartsAt"/>. It is display data only and is never published.</summary>
    public PlaybackStateChangedEvent ToPlaybackState() =>
        new()
        {
            BroadcasterId = BroadcasterId,
            OccurredAt = OccurredAt,
            IsPlaying = true,
            TrackName = TrackName,
            Artist = Artist,
            Album = Album,
            AlbumArtUrl = AlbumArtUrl,
            DurationMs = DurationMs,
            ProgressMs = 0,
            Provider = Provider,
            TrackUri = TrackUri,
            ArtistId = ArtistId,
            ObservedAt = StartsAt,
        };
}
