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
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>Song requests open and close for the whole streamer, whichever chat asks for it.</summary>
public sealed class MainChannelSongRequestIntakeService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] ISongRequestIntakeService inner,
    MainChannel mainChannel
) : ISongRequestIntakeService
{
    public Task<Result<bool>> SetRequestsOpenAsync(
        string broadcasterId,
        bool open,
        CancellationToken cancellationToken = default
    ) =>
        mainChannel.RunAsync(
            broadcasterId,
            main => inner.SetRequestsOpenAsync(main, open, cancellationToken),
            cancellationToken
        );
}
