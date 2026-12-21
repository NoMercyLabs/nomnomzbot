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
using NomNomzBot.Application.Abstractions.Content;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Infrastructure.CustomCode;

namespace NomNomzBot.Infrastructure.Content.CustomCode;

/// <summary>
/// Puts every host a saved script calls on its own channel's allowed-hosts list, once, before script web calls
/// obey that list (Stoney's yes, 2026-12-21), so no working script breaks. A host the channel already has a row
/// for stays as the streamer left it. A marker row makes it run once: a script saved later with a new host is
/// refused and raised in the inbox, never listed behind the streamer's back.
/// </summary>
public sealed class ScriptFetchHostBackfillSeeder(IApplicationDbContext db) : ISeeder
{
    private const string MarkerKey = "system:scripts:fetchHostBackfill";

    // Matches the dashboard's default for a host the streamer adds by hand.
    private const int DefaultMaxResponseBytes = 64 * 1024;

    public int Order => 15;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        bool done = await db
            .Configurations.IgnoreQueryFilters()
            .AnyAsync(row => row.BroadcasterId == null && row.Key == MarkerKey, ct);
        if (done)
            return;

        IReadOnlyList<UnlistedScriptHost> unlisted = await new ScriptFetchHostAudit(
            db
        ).FindUnlistedAsync(ct);
        HashSet<(Guid Channel, string Host)> existing = await ExistingRowsAsync(ct);

        foreach (
            (Guid channel, string host) in unlisted
                .Select(found => (found.BroadcasterId, found.Host))
                .Distinct()
                .Where(pair => !existing.Contains(pair))
        )
            db.HttpEgressAllowlists.Add(
                new()
                {
                    BroadcasterId = channel,
                    Fqdn = host,
                    IsEnabled = true,
                    MaxResponseBytes = DefaultMaxResponseBytes,
                }
            );

        db.Configurations.Add(
            new()
            {
                BroadcasterId = null,
                Key = MarkerKey,
                Value = "done",
            }
        );
        await db.SaveChangesAsync(ct);
    }

    // Every row, switched off or deleted too: those are the streamer's choice and stay as they are.
    private async Task<HashSet<(Guid Channel, string Host)>> ExistingRowsAsync(
        CancellationToken ct
    ) =>
        [
            .. (
                await db
                    .HttpEgressAllowlists.IgnoreQueryFilters()
                    .AsNoTracking()
                    .Select(row => new { row.BroadcasterId, row.Fqdn })
                    .ToListAsync(ct)
            ).Select(row => (row.BroadcasterId, row.Fqdn.ToLowerInvariant())),
        ];
}
