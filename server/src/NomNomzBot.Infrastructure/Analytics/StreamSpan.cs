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

namespace NomNomzBot.Infrastructure.Analytics;

/// <summary>
/// When a stream ran, in UTC. A stream without an end that has a later stream after it ends where that one
/// starts; the newest stream without an end is live and ends at <see cref="DateTime.MaxValue"/>.
/// </summary>
internal sealed record StreamSpan(string Id, DateTime Start, DateTime End)
{
    /// <summary>All streams of a channel, oldest first.</summary>
    public static async Task<List<StreamSpan>> LoadAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        // Ordered and compared in memory: SQLite cannot compare a DateTimeOffset in SQL.
        var rows = await db
            .Streams.Where(s => s.ChannelId == broadcasterId && s.StartedAt != null)
            .Select(s => new
            {
                s.Id,
                s.StartedAt,
                s.EndedAt,
            })
            .ToListAsync(ct);
        var ordered = rows.OrderBy(row => row.StartedAt).ToList();

        List<StreamSpan> spans = [];
        for (int index = 0; index < ordered.Count; index++)
        {
            DateTimeOffset? end =
                ordered[index].EndedAt ?? ordered.ElementAtOrDefault(index + 1)?.StartedAt;
            spans.Add(
                new(
                    ordered[index].Id,
                    ordered[index].StartedAt.GetValueOrDefault().UtcDateTime,
                    end?.UtcDateTime ?? DateTime.MaxValue
                )
            );
        }
        return spans;
    }

    /// <summary>The part of a period inside this stream, or null when they do not touch.</summary>
    public (DateTime Start, DateTime End)? Clip(DateTime start, DateTime end)
    {
        DateTime from = start > Start ? start : Start;
        DateTime to = end < End ? end : End;
        return from <= to ? (from, to) : null;
    }
}
