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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Vts.Entities;
using NomNomzBot.Domain.Vts.Events;

namespace NomNomzBot.Infrastructure.Vts.Transport;

/// <summary>
/// Saves what a link attempt proved on the connection row and tells the dashboards, the same for the
/// direct link and the bridge.
/// </summary>
internal static class VtsLinkStatus
{
    public const string Connected = "connected";
    public const string Error = "error";

    public static async Task SaveAsync(
        IApplicationDbContext db,
        IEventBus eventBus,
        TimeProvider clock,
        VtsConnection connection,
        string status
    )
    {
        connection.Status = status;
        if (status == Connected)
            connection.LastConnectedAt = clock.GetUtcNow().UtcDateTime;
        // What the link proved is true even when the caller gave up waiting.
        await db.SaveChangesAsync(CancellationToken.None);
        await eventBus.PublishAsync(
            new VtsStatusChangedEvent
            {
                BroadcasterId = connection.BroadcasterId,
                OccurredAt = clock.GetUtcNow(),
                Status = status,
            }
        );
    }
}
