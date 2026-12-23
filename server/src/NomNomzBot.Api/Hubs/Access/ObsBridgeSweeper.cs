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

using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Obs.Entities;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>Closes the bridge connections whose token no longer connects: rotated out, or the bridge turned off.</summary>
public sealed class ObsBridgeSweeper(
    ObsBridgeConnections connections,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider
) : IConnectionSweeper
{
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<(HubCallerContext Context, Guid BroadcasterId, string TokenHash)> bridges =
            connections.Snapshot();
        if (bridges.Count == 0)
            return 0;

        List<Guid> channels = [.. bridges.Select(bridge => bridge.BroadcasterId).Distinct()];
        using IServiceScope scope = scopeFactory.CreateScope();
        List<ObsConnection> rows = await scope
            .ServiceProvider.GetRequiredService<IApplicationDbContext>()
            .ObsConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(row => channels.Contains(row.BroadcasterId))
            .ToListAsync(cancellationToken);

        DateTime now = timeProvider.GetUtcNow().UtcDateTime;
        int ended = 0;
        foreach ((HubCallerContext context, Guid broadcasterId, string tokenHash) in bridges)
        {
            Func<ObsConnection, bool> accepts = ObsConnection.Accepting(tokenHash, now).Compile();
            if (rows.Any(row => row.BroadcasterId == broadcasterId && accepts(row)))
                continue;

            context.Abort();
            ended++;
        }
        return ended;
    }
}
