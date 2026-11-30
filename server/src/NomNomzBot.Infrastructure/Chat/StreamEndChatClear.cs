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

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Tells the end-of-stream cleanup (a bot such as Sery_Bot wipes chat a few minutes after the stream) apart from a
/// moderation clear. A cleanup removes nothing from the history. Twitch does not name the actor on the clear itself,
/// so the rule reads the stream state: the channel is offline and its stream ended a short while ago.
/// </summary>
public static class StreamEndChatClear
{
    private static readonly TimeSpan CleanupWindow = TimeSpan.FromMinutes(10);

    public static async Task<bool> IsCleanupAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        DateTimeOffset clearedAt,
        CancellationToken ct
    )
    {
        if (await db.Channels.AnyAsync(c => c.Id == broadcasterId && c.IsLive, ct))
            return false;

        // The times are compared in memory: SQLite cannot compare a DateTimeOffset column.
        List<DateTimeOffset?> ends = await db
            .Streams.Where(s => s.ChannelId == broadcasterId && s.EndedAt != null)
            .Select(s => s.EndedAt)
            .ToListAsync(ct);

        return ends.Any(end => end <= clearedAt && clearedAt - end <= CleanupWindow);
    }
}
