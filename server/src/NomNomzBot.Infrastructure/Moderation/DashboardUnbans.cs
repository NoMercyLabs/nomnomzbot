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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;

namespace NomNomzBot.Infrastructure.Moderation;

internal sealed record DashboardUnban(string Platform, string PlatformUserId, DateTime At);

/// <summary>
/// The unbans made on the dashboard of one channel, read from the action log. Kick and YouTube send no unban
/// event, so this is the only place that knows them.
/// </summary>
internal static class DashboardUnbans
{
    // Only the value: the spacing of the stored JSON differs where Postgres rewrote it.
    private const string UnbanMarker = "\"unban\"";

    public static async Task<List<DashboardUnban>> ReadAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        var rows = await db
            .Records.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(record =>
                record.BroadcasterId == broadcasterId
                && record.RecordType == ModerationActionRecord.RecordType
                && record.DeletedAt == null
                && record.Data.Contains(UnbanMarker)
            )
            .Select(record => new { record.Data, record.CreatedAt })
            .ToListAsync(ct);
        if (rows.Count == 0)
            return [];

        string? stored = await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.Id == broadcasterId)
            .Select(channel => channel.Provider)
            .FirstOrDefaultAsync(ct);
        string home = string.IsNullOrEmpty(stored) ? AuthEnums.Platform.Twitch : stored;

        List<DashboardUnban> unbans = [];
        foreach (var row in rows)
        {
            ModerationActionData? action = JsonSerializer.Deserialize<ModerationActionData>(
                row.Data
            );
            if (
                action?.Action == ModerationHistoryEntryKinds.Unban
                && action.TargetUserId is { } target
            )
                unbans.Add(new(PlatformOf(action.Provider, home), target, row.CreatedAt));
        }

        return unbans;
    }

    // Older actions on a Kick or YouTube channel were stored as Twitch; nobody on such a channel is a Twitch person.
    private static string PlatformOf(string? stored, string home) =>
        string.IsNullOrEmpty(stored) || stored == AuthEnums.Platform.Twitch ? home : stored;
}
