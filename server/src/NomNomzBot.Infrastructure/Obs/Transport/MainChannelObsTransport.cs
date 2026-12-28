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
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Obs.Transport;

/// <summary>One OBS per streamer: a request from a linked channel goes to the OBS of the main channel.</summary>
public sealed class MainChannelObsTransport(IObsTransport inner, MainChannelLookup mainChannel)
    : IObsTransport
{
    public async Task<Result<ObsResponse>> SendAsync(
        Guid broadcasterId,
        Guid commandId,
        ObsRequest request,
        CancellationToken ct = default
    ) =>
        await inner.SendAsync(await mainChannel.OfAsync(broadcasterId, ct), commandId, request, ct);

    public async Task<Result<IReadOnlyList<ObsResponse>>> SendBatchAsync(
        Guid broadcasterId,
        Guid commandId,
        ObsRequestBatch batch,
        CancellationToken ct = default
    ) =>
        await inner.SendBatchAsync(
            await mainChannel.OfAsync(broadcasterId, ct),
            commandId,
            batch,
            ct
        );
}
