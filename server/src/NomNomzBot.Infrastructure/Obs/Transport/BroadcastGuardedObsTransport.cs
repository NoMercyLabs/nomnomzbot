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
using NomNomzBot.Application.Obs;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Infrastructure.Obs.Transport;

/// <summary>
/// Every OBS request passes here, so a person without the broadcast right cannot end the stream with any
/// request. A run without a person follows the channel's own configuration and passes.
/// </summary>
public sealed class BroadcastGuardedObsTransport(IObsTransport inner, ObsBroadcastRight broadcast)
    : IObsTransport
{
    private const string Refusal =
        "Starting, stopping or pausing the stream or a recording needs the broadcast control permission (obs:control:broadcast).";

    public async Task<Result<ObsResponse>> SendAsync(
        Guid broadcasterId,
        Guid commandId,
        ObsRequest request,
        CancellationToken ct = default
    )
    {
        if (
            ObsBroadcastRequests.NeedsRight(request)
            && !await broadcast.IsHeldAsync(broadcasterId, ct)
        )
            return Result.Failure<ObsResponse>(Refusal, "FORBIDDEN");
        return await inner.SendAsync(broadcasterId, commandId, request, ct);
    }

    public async Task<Result<IReadOnlyList<ObsResponse>>> SendBatchAsync(
        Guid broadcasterId,
        Guid commandId,
        ObsRequestBatch batch,
        CancellationToken ct = default
    )
    {
        if (
            batch.Requests.Any(ObsBroadcastRequests.NeedsRight)
            && !await broadcast.IsHeldAsync(broadcasterId, ct)
        )
            return Result.Failure<IReadOnlyList<ObsResponse>>(Refusal, "FORBIDDEN");
        return await inner.SendBatchAsync(broadcasterId, commandId, batch, ct);
    }
}
