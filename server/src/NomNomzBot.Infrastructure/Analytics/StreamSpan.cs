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
/// starts; the newest stream without an end is live and ends at <see cref="DateTime.MaxValue"/>. Rows of one
/// channel with the same start are one stream: <see cref="Ids"/> holds them all, <see cref="Id"/> the first.
/// </summary>
internal sealed record StreamSpan(
    string Id,
    IReadOnlyList<string> Ids,
    DateTime Start,
    DateTime End
)
{
    /// <summary>All streams of a channel, oldest first. No two of them share a minute.</summary>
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
        var streams = rows.GroupBy(row => row.StartedAt.GetValueOrDefault().UtcDateTime)
            .OrderBy(stream => stream.Key)
            .ToList();

        List<StreamSpan> spans = [];
        for (int index = 0; index < streams.Count; index++)
        {
            List<string> ids =
            [
                .. streams[index].Select(row => row.Id).Order(StringComparer.Ordinal),
            ];
            DateTime? next = streams.ElementAtOrDefault(index + 1)?.Key;
            DateTime end = EndOf([.. streams[index].Select(row => row.EndedAt)], next);
            spans.Add(new(ids[0], ids, streams[index].Key, end));
        }
        return spans;
    }

    /// <summary>
    /// The latest end the rows of one stream hold. The newest stream with an open row still runs. A channel has
    /// one stream at a time, so a stream never runs past the start of the next one.
    /// </summary>
    private static DateTime EndOf(List<DateTimeOffset?> ends, DateTime? next)
    {
        DateTime? latest = ends.Max()?.UtcDateTime;
        if (next is not { } nextStart)
            return ends.Contains(null) ? DateTime.MaxValue : latest ?? DateTime.MaxValue;
        return latest < nextStart ? latest.Value : nextStart;
    }

    /// <summary>The part of a period inside this stream, or null when they do not touch.</summary>
    public (DateTime Start, DateTime End)? Clip(DateTime start, DateTime end)
    {
        DateTime from = start > Start ? start : Start;
        DateTime to = end < End ? end : End;
        return from <= to ? (from, to) : null;
    }
}
