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

using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>
/// Runs work on the main channel of a streamer, whichever of their channels asked for it. A service that is
/// one per streamer (music, song requests) maps its channel here.
/// </summary>
public sealed class MainChannel(
    IApplicationDbContext db,
    IChannelRegistry registry,
    ICurrentTenantService tenant
)
{
    /// <summary>Runs <paramref name="run"/> with the id of the main channel, past the filter of a linked request.</summary>
    public async Task<T> RunAsync<T>(
        Guid channelId,
        Func<Guid, Task<T>> run,
        CancellationToken cancellationToken
    )
    {
        Guid main = await ConfigOwner.ResolveAsync(registry, db, channelId, cancellationToken);
        return await LinkedChannelRun.RunAsync(
            tenant,
            db,
            channelId,
            () => run(main),
            cancellationToken
        );
    }

    /// <summary>The same for a service that takes the id as text. Text that is no id goes through unchanged.</summary>
    public Task<T> RunAsync<T>(
        string channelId,
        Func<string, Task<T>> run,
        CancellationToken cancellationToken
    ) =>
        Guid.TryParse(channelId, out Guid id) switch
        {
            true => RunAsync(id, main => run(main.ToString()), cancellationToken),
            false => run(channelId),
        };

    /// <summary>The main channel as the bot holds it in memory; a channel that is not loaded stands for itself.</summary>
    public string InMemory(string channelId) =>
        Guid.TryParse(channelId, out Guid id) switch
        {
            true => (registry.Get(id)?.ConfigBroadcasterId ?? id).ToString(),
            false => channelId,
        };
}
