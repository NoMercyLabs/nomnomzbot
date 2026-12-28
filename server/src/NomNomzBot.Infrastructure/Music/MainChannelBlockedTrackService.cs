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

/// <summary>One list of banned songs per streamer: a linked channel uses that of the main channel.</summary>
public sealed class MainChannelBlockedTrackService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IBlockedTrackService inner,
    MainChannel mainChannel
) : IBlockedTrackService
{
    public Task<Result<BlockedTrackDto>> BlockAsync(
        Guid broadcasterId,
        BlockTrackRequest request,
        CancellationToken ct = default
    ) => mainChannel.RunAsync(broadcasterId, main => inner.BlockAsync(main, request, ct), ct);

    public Task<Result> UnblockAsync(
        Guid broadcasterId,
        Guid blockedTrackId,
        CancellationToken ct = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.UnblockAsync(main, blockedTrackId, ct),
            ct
        );

    public Task<Result<BlockedTrackDto>> FindAsync(
        Guid broadcasterId,
        string? song,
        CancellationToken ct = default
    ) => mainChannel.RunAsync(broadcasterId, main => inner.FindAsync(main, song, ct), ct);

    public Task<Result<PagedList<BlockedTrackDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => mainChannel.RunAsync(broadcasterId, main => inner.ListAsync(main, pagination, ct), ct);

    public Task<bool> IsBlockedAsync(
        Guid broadcasterId,
        string trackUri,
        CancellationToken ct = default
    ) => mainChannel.RunAsync(broadcasterId, main => inner.IsBlockedAsync(main, trackUri, ct), ct);

    public Task<int> CountByBlockerAsync(
        Guid broadcasterId,
        string blockedByUserId,
        CancellationToken ct = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.CountByBlockerAsync(main, blockedByUserId, ct),
            ct
        );
}
