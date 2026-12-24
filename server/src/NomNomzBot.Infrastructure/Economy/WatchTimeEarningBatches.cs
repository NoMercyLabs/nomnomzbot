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
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Infrastructure.Analytics;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Turns the watch sessions of one stream into the batch the earning service pays. The live worker and the
/// one-time history run both use it, so they ask for the same windows.
/// </summary>
internal static class WatchTimeEarningBatches
{
    /// <summary>The window of a WatchTime rule that names none.</summary>
    public const int DefaultWindowSeconds = 300;

    /// <summary>The confirmed viewers of the stream without the bots, or null when there is nobody to pay.</summary>
    public static async Task<WatchTimeBatchRequest?> ForStreamAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        StreamSpan stream,
        int? windowSeconds,
        bool fromHistory,
        CancellationToken ct
    )
    {
        List<WatchSession> sessions = await db
            .WatchSessions.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(session =>
                session.BroadcasterId == broadcasterId
                && session.StreamId != null
                && stream.Ids.Contains(session.StreamId)
            )
            .OrderBy(session => session.Id)
            .ToListAsync(ct);
        // One viewer has a session per stream row; together they are the one time this viewer watched.
        List<IGrouping<Guid, WatchSession>> confirmed =
        [
            .. sessions
                .GroupBy(session => session.ViewerUserId)
                .Where(own => own.Any(session => session.PresenceConfirmed)),
        ];
        HashSet<Guid> bots = await WatchTimeBots.AmongAsync(
            db,
            [.. confirmed.Select(own => own.Key)],
            ct
        );

        List<WatchTimeViewer> viewers = [];
        foreach (IGrouping<Guid, WatchSession> own in confirmed)
        {
            (DateTime Start, DateTime End)? part = stream.Clip(
                own.Min(session => session.StartedAt),
                own.Max(WatchSessionRebuildPlan.EndOf)
            );
            if (part is not { } watched || bots.Contains(own.Key))
                continue;
            viewers.Add(
                new(
                    own.Key,
                    (int)Math.Min((watched.End - watched.Start).TotalSeconds, int.MaxValue),
                    PresenceVerified: true,
                    RoleLevel: null,
                    watched.Start
                )
            );
        }
        if (viewers.Count == 0)
            return null;
        return new(viewers, windowSeconds ?? DefaultWindowSeconds, stream.Id, fromHistory);
    }
}
