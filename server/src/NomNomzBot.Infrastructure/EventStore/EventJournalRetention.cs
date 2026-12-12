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

namespace NomNomzBot.Infrastructure.EventStore;

/// <summary>
/// The retention rule for the event journal. Only the event types in <see cref="TrimmableEventTypes"/> are ever
/// deleted, and only when they are older than the cutoff. Each one is operational noise (connection state,
/// raw EventSub copies, playback state, OBS state, spoken-line logs) that no projection reads, so a replay and
/// every read model give the same result with or without the old rows. Money, chat, moderation and security rows
/// are not in the list and are kept for ever.
/// </summary>
public static class EventJournalRetention
{
    /// <summary>
    /// The journal <c>EventType</c> values the rule may delete. A test keeps this list apart from every
    /// projection's subscribed set: add a type here only after proving no projection reads it.
    /// </summary>
    public static readonly IReadOnlyList<string> TrimmableEventTypes =
    [
        "EventSubNotificationJournaledEvent",
        "EventSubConnectedEvent",
        "ObsEventReceivedEvent",
        "PlaybackStateChangedEvent",
        "SongChangedEvent",
        "TtsUtteranceDispatchedEvent",
    ];

    private const int BatchSize = 5_000;

    /// <summary>
    /// Deletes the trimmable rows recorded before <paramref name="cutoffUtc"/>, in batches so one pass never
    /// holds a long lock. Returns how many rows it deleted.
    /// </summary>
    public static async Task<int> TrimAsync(
        IApplicationDbContext db,
        DateTime cutoffUtc,
        CancellationToken ct
    )
    {
        int total = 0;
        while (true)
        {
            List<long> ids = await db
                .EventJournals.Where(row =>
                    TrimmableEventTypes.Contains(row.EventType) && row.RecordedAt < cutoffUtc
                )
                .OrderBy(row => row.Id)
                .Select(row => row.Id)
                .Take(BatchSize)
                .ToListAsync(ct);
            if (ids.Count == 0)
                return total;

            total += await db
                .EventJournals.Where(row => ids.Contains(row.Id))
                .ExecuteDeleteAsync(ct);
        }
    }
}
