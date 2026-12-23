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

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Stores a <c>ChannelEvents</c> row for an event no alert handler logs. The row carries the event's own id, so the
/// overlay alert, the live line and the reloaded line all point at the same event, and a re-delivery stores nothing.
/// </summary>
internal static class ChannelEventLog
{
    public static async Task StoreAsync(
        IApplicationDbContext db,
        IDomainEvent source,
        string type,
        object data,
        CancellationToken ct
    )
    {
        string id = source.EventId.ToString();
        if (await db.ChannelEvents.AnyAsync(row => row.Id == id, ct))
            return;

        db.ChannelEvents.Add(
            new()
            {
                Id = id,
                ChannelId = source.BroadcasterId,
                Type = type,
                Data = JsonSerializer.Serialize(data, JsonSerializerOptions.Web),
                CreatedAt = source.OccurredAt.UtcDateTime,
            }
        );
        await db.SaveChangesAsync(ct);
    }
}
