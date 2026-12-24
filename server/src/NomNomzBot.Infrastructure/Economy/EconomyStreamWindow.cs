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
using NomNomzBot.Infrastructure.Analytics;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Shared per-stream window for the economy caps (catalog / game / jar): the start of a channel's current
/// stream — its latest stream row, ordered by <c>CreatedAt</c> (SQLite cannot order by the
/// <c>DateTimeOffset StartedAt</c>; the latest-created stream is the current one). Null when the channel has no
/// stream record — then a per-stream cap is moot.
/// </summary>
internal static class EconomyStreamWindow
{
    public static async Task<DateTime?> CurrentStreamStartAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        DateTimeOffset? startedAt = await db
            .Streams.Where(s => s.ChannelId == broadcasterId)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => s.StartedAt)
            .FirstOrDefaultAsync(ct);
        return startedAt?.UtcDateTime;
    }

    /// <summary>
    /// The stream a past moment belongs to: its start and the start of the stream after it. A moment after the
    /// end still belongs to that stream, like a live payment does. Null before the first stream.
    /// </summary>
    public static async Task<(DateTime Start, DateTime Next)?> StreamAtAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        DateTime at,
        CancellationToken ct
    )
    {
        List<StreamSpan> streams = await StreamSpan.LoadAsync(db, broadcasterId, ct);
        int index = streams.FindLastIndex(stream => stream.Start <= at);
        if (index < 0)
            return null;
        return (
            streams[index].Start,
            streams.ElementAtOrDefault(index + 1)?.Start ?? DateTime.MaxValue
        );
    }
}
