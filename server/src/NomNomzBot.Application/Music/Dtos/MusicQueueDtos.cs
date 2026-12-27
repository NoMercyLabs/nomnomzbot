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

using System.ComponentModel.DataAnnotations;

namespace NomNomzBot.Application.Music.Dtos;

/// <summary>Request to add a song to the queue.</summary>
public sealed record SongRequestDto
{
    [Required, MaxLength(500)]
    public required string Query { get; init; }

    [MaxLength(50)]
    public string? RequestedBy { get; init; }
}

/// <summary>Request to drop a queued song at a new zero-based position in the queue.</summary>
public sealed record MoveQueueItemDto
{
    public required int ToPosition { get; init; }
}

/// <summary>
/// Names one queued song. The code follows the song when the queue moves; the zero-based position is used
/// only without a code (older clients, and requests queued before codes existed).
/// </summary>
public sealed record QueuedSongRef(int Position, string? Code)
{
    public bool HasCode => !string.IsNullOrWhiteSpace(Code);
}

/// <summary>Request to put a just removed or banned song back in the queue, by its code.</summary>
public sealed record RestoreQueueItemDto
{
    [Required, MaxLength(10)]
    public required string Code { get; init; }
}

/// <summary>Request to remove every queued song of one requester (display name, case-insensitive).</summary>
public sealed record RemoveRequesterSongsDto
{
    public required string RequestedBy { get; init; }
}

/// <summary>How many queued songs a bulk removal took out.</summary>
public sealed record RemovedSongsDto(int RemovedCount);

/// <summary>A queue item with its zero-based position and the number viewers see
/// (<see cref="Services.QueueNumbering"/> — the one <c>!queue</c> prints and <c>!wrongsong N</c> reads back).
/// <paramref name="Cost"/> is 0 for a free request. <paramref name="Code"/> names the song itself, wherever it
/// moves; it is empty for a request queued before codes existed.</summary>
public sealed record QueueItemDto(
    int Position,
    int Number,
    string TrackName,
    string Artist,
    string? ImageUrl,
    int DurationMs,
    string? RequestedBy,
    int Cost = 0,
    string? RequesterId = null,
    string? RequesterColor = null,
    bool WaitsForMusicPlayer = false,
    // The platform RequesterId belongs to; null when the requester's account is not stored.
    string? RequesterPlatform = null,
    string Code = ""
);

/// <summary>Current now-playing state. <paramref name="ShuffleState"/> and <paramref name="RepeatState"/>
/// ("off" | "track" | "context") are the live player toggles the dashboard renders — false/"off" on providers
/// that do not report them.</summary>
public sealed record NowPlayingDto(
    string? TrackName,
    string? Artist,
    string? Album,
    string? ImageUrl,
    int DurationMs,
    int ProgressMs,
    bool IsPlaying,
    int Volume,
    string? RequestedBy,
    string Provider,
    bool ShuffleState,
    string RepeatState,
    bool CanSetShuffle = true,
    bool CanSetRepeat = true,
    bool CanSkipNext = true,
    bool CanSkipPrevious = true,
    bool CanSeek = true,
    bool CanPause = true,
    bool CanResume = true,
    string? RequesterId = null,
    string? RequesterColor = null,
    string? TrackUri = null,
    string? Engine = null,
    string? ItemId = null,
    string? Title = null,
    IReadOnlyList<string>? Artists = null,
    string? AlbumArtUrl = null,
    bool Muted = false,
    string? State = null,
    // True when the song is in the owner's saved songs (Liked Songs); null when the provider cannot say.
    bool? IsSaved = null,
    // The platform RequesterId belongs to; null when the requester's account is not stored.
    string? RequesterPlatform = null
)
{
    /// <summary>Adds the one now-playing shape (music-playback-determinism.md section 2.1) to this read.
    /// The older fields stay as they are; <see cref="Volume"/> and <see cref="IsPlaying"/> are kept as read.</summary>
    public NowPlayingDto WithShape(NowPlayingShapeDto shape) =>
        this with
        {
            Engine = shape.Engine,
            ItemId = shape.ItemId,
            Title = shape.Title,
            Artists = shape.Artists,
            AlbumArtUrl = shape.AlbumArtUrl,
            Muted = shape.Muted,
            State = shape.State,
        };
}

/// <summary>Full music queue including now playing and upcoming tracks.</summary>
public sealed record MusicQueueDto(
    NowPlayingDto? NowPlaying,
    IReadOnlyList<QueueItemDto> Queue,
    bool RequestsOpen,
    // Why no request plays (a PlaybackBlockedReason name); null when playback is not blocked.
    string? BlockedReason = null
);
