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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Sandbox;

/// <summary>
/// The one answer to "may this channel reach this host": a row on the channel's allowed-hosts list that is switched
/// on and not deleted. The host compares without case, as DNS does. This is the list the streamer sees on the
/// dashboard, so every egress path asks it here and nowhere else.
/// </summary>
public static class EgressHostAllowlist
{
    /// <summary>The rows that count: switched on and not deleted, across every channel.</summary>
    public static IQueryable<HttpEgressAllowlist> Listed(IApplicationDbContext db) =>
        db
            .HttpEgressAllowlists.IgnoreQueryFilters()
            .Where(row => row.IsEnabled && row.DeletedAt == null);

    public static Task<bool> IsHostAllowedAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string host,
        CancellationToken ct
    )
    {
        string wanted = host.ToLowerInvariant();
        return Listed(db)
            .AnyAsync(
                row => row.BroadcasterId == broadcasterId && row.Fqdn.ToLower() == wanted,
                ct
            );
    }
}
