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

/// <summary>One song history per streamer: a linked channel reads that of the main channel.</summary>
public sealed class MainChannelMusicHistoryReader(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IMusicHistoryReader inner,
    MainChannel mainChannel
) : IMusicHistoryReader
{
    public Task<Result<List<SongHistoryItemDto>>> GetRecentAsync(
        Guid broadcasterId,
        int limit,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.GetRecentAsync(main, limit, cancellationToken),
            cancellationToken
        );

    public Task<Result<List<TopRequesterDto>>> GetTopRequestersAsync(
        Guid broadcasterId,
        int limit,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.GetTopRequestersAsync(main, limit, cancellationToken),
            cancellationToken
        );

    public Task<IReadOnlyDictionary<string, RequesterIdentityDto>> QueuedRequestersAsync(
        Guid broadcasterId,
        IReadOnlyCollection<string> requestIds,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.QueuedRequestersAsync(main, requestIds, cancellationToken),
            cancellationToken
        );

    public Task<RequesterIdentityDto?> PlayingRequesterAsync(
        Guid broadcasterId,
        string trackUri,
        string requestedBy,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.PlayingRequesterAsync(main, trackUri, requestedBy, cancellationToken),
            cancellationToken
        );

    public Task<Dictionary<string, RequesterIdentityDto>> ResolveRequestersAsync(
        IReadOnlyCollection<string> displayNames,
        CancellationToken cancellationToken = default
    ) => inner.ResolveRequestersAsync(displayNames, cancellationToken);

    public Task<StoredSongRequester?> LastRequesterOfAsync(
        Guid broadcasterId,
        string trackUri,
        DateTime since,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.LastRequesterOfAsync(main, trackUri, since, cancellationToken),
            cancellationToken
        );
}
