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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;

namespace NomNomzBot.Application.Music.Services;

/// <summary>
/// Changes one song in the request queue for a moderator. A song named by its code is found wherever it is
/// now, so a queue that moved after the click never hits another song.
/// </summary>
public interface ISongRequestQueueEditor
{
    /// <summary>Takes the song out of the queue. <see cref="RestoreAsync"/> can put it back.</summary>
    Task<Result> RemoveAsync(
        string broadcasterId,
        QueuedSongRef song,
        CancellationToken cancellationToken = default
    );

    /// <summary>Makes the song the next one to play.</summary>
    Task<Result> PromoteAsync(
        string broadcasterId,
        QueuedSongRef song,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Places the song at <paramref name="toPosition"/>. For a song named by its code, a position past the
    /// end of the queue means the last place.
    /// </summary>
    Task<Result> MoveAsync(
        string broadcasterId,
        QueuedSongRef song,
        int toPosition,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Bans the song from later requests and takes it out of the queue. <see cref="RestoreAsync"/> lifts the
    /// ban and puts the song back.
    /// </summary>
    Task<Result<BlockedTrackDto>> BanAsync(
        string broadcasterId,
        QueuedSongRef song,
        string? moderatorUserId,
        string? reason = null,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Puts a song that was just removed or banned back at its old place. Fails with <c>NOT_FOUND</c> when it
    /// was removed too long ago, and with <c>DUPLICATE_TRACK</c> when the song is in the queue again.
    /// </summary>
    Task<Result> RestoreAsync(
        string broadcasterId,
        string code,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Puts back every song the channel's newest removal took out: one song, or all songs of a cleared
    /// requester. Returns how many came back. Fails with <c>NOT_FOUND</c> when nothing was removed in the
    /// last two minutes, and with <c>DUPLICATE_TRACK</c> when all of them are in the queue again.
    /// </summary>
    Task<Result<int>> RestoreNewestAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    );
}
