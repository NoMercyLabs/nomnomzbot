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
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Obs;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;

namespace NomNomzBot.Infrastructure.Obs.Transport;

/// <summary>
/// Every OBS request passes here, so a person without the broadcast right cannot end the stream by any road.
/// The person is the actor of the sanction in force; a run without a person (a chat command, a timer) follows
/// the channel's own configuration and passes.
/// </summary>
public sealed class BroadcastGuardedObsTransport(
    IObsTransport inner,
    IOutboundSanctionAccessor sanctions,
    IServiceScopeFactory scopeFactory
) : IObsTransport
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
        if (ObsBroadcastRequests.NeedsRight(request) && !await MayBroadcastAsync(broadcasterId, ct))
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
            && !await MayBroadcastAsync(broadcasterId, ct)
        )
            return Result.Failure<IReadOnlyList<ObsResponse>>(Refusal, "FORBIDDEN");
        return await inner.SendBatchAsync(broadcasterId, commandId, batch, ct);
    }

    private async Task<bool> MayBroadcastAsync(Guid broadcasterId, CancellationToken ct)
    {
        OutboundSanction? sanction = sanctions.Current;
        if (sanction?.ActorUserId is not { } actor)
            return sanction?.Basis != OutboundSanctionBasis.UserAction;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        Result<bool> allowed = await scope
            .ServiceProvider.GetRequiredService<IActionAuthorizationService>()
            .AuthorizeActionAsync(actor, broadcasterId, ObsBroadcastRequests.ActionKey, ct);
        return allowed is { IsSuccess: true, Value: true };
    }
}
