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
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// The times whose names stay off lists and labels: each lockdown, and the last minute before it, when the
/// raid that caused it came in. The event_ticker and recent_followers widgets drop the same minute live.
/// </summary>
internal sealed class LockdownHeldTimes(IReadOnlyList<(DateTime From, DateTime Until)> times)
{
    private static readonly TimeSpan RaidLead = TimeSpan.FromMinutes(1);

    public bool Covers(DateTime at) => times.Any(time => time.From <= at && at < time.Until);

    public static async Task<LockdownHeldTimes> LoadAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        List<Guid> channels = await ConfigOwner.ChannelsOnStreamAsync(db, broadcasterId, ct);
        var windows = await db
            .LockdownWindows.IgnoreQueryFilters()
            .Where(window => channels.Contains(window.BroadcasterId) && window.DeletedAt == null)
            .Select(window => new { window.StartedAt, window.ExpiresAt })
            .ToListAsync(ct);
        return new([.. windows.Select(window => (window.StartedAt - RaidLead, window.ExpiresAt))]);
    }
}
