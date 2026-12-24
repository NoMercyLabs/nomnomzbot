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

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// Answers whether the person behind the current work may start and stop the stream on a channel. The person is
/// the actor of the sanction in force; work without a person (a chat command, a timer, a seeder) may.
/// </summary>
public sealed class ObsBroadcastRight(
    IOutboundSanctionAccessor sanctions,
    IServiceScopeFactory scopeFactory
)
{
    public async Task<bool> IsHeldAsync(Guid broadcasterId, CancellationToken ct)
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
