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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>One queue per streamer: a moderator in a linked chat edits the queue of the main channel.</summary>
public sealed class MainChannelSongRequestQueueEditor(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] ISongRequestQueueEditor inner,
    MainChannel mainChannel
) : ISongRequestQueueEditor
{
    public Task<Result> RemoveAsync(
        string broadcasterId,
        QueuedSongRef song,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.RemoveAsync(main, song, cancellationToken),
            cancellationToken
        );

    public Task<Result> PromoteAsync(
        string broadcasterId,
        QueuedSongRef song,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.PromoteAsync(main, song, cancellationToken),
            cancellationToken
        );

    public Task<Result> MoveAsync(
        string broadcasterId,
        QueuedSongRef song,
        int toPosition,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.MoveAsync(main, song, toPosition, cancellationToken),
            cancellationToken
        );

    public Task<Result<BlockedTrackDto>> BanAsync(
        string broadcasterId,
        QueuedSongRef song,
        string? moderatorUserId,
        string? reason = null,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.BanAsync(main, song, moderatorUserId, reason, cancellationToken),
            cancellationToken
        );

    public Task<Result> RestoreAsync(
        string broadcasterId,
        string code,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.RestoreAsync(main, code, cancellationToken),
            cancellationToken
        );

    public Task<Result<int>> RestoreNewestAsync(
        string broadcasterId,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.RestoreNewestAsync(main, cancellationToken),
            cancellationToken
        );
}
