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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>
/// The main channel of a streamer, for a service that lives as long as the bot. It asks in a scope of its own,
/// so the tenant filter of a linked request does not hide the main channel.
/// </summary>
public sealed class MainChannelLookup(IServiceScopeFactory scopeFactory)
{
    public async Task<Guid> OfAsync(Guid channelId, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        return await ConfigOwner.ResolveAsync(
            scope.ServiceProvider.GetRequiredService<IChannelRegistry>(),
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            channelId,
            cancellationToken
        );
    }
}
