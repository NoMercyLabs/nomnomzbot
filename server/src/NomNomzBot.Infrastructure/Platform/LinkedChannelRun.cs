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

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>
/// A command or pipeline started from the dashboard while a linked Kick or YouTube channel is open. The tenant
/// filter of that request hides the rows of the main channel (its points, games and media share), so the run
/// goes without the filter, as it does from a chat line. The request gets its channel back afterwards.
/// </summary>
internal static class LinkedChannelRun
{
    public static async Task<T> RunAsync<T>(
        ICurrentTenantService? tenant,
        IApplicationDbContext db,
        Guid channelId,
        Func<Task<T>> run,
        CancellationToken ct
    )
    {
        if (
            tenant?.BroadcasterId is not { } requesting
            || await ConfigOwner.ResolveAsync(db, channelId, ct) == channelId
        )
            return await run();

        tenant.Clear();
        try
        {
            return await run();
        }
        finally
        {
            tenant.SetTenant(requesting);
        }
    }
}
