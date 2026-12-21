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
using NomNomzBot.Infrastructure.Platform.Security;

namespace NomNomzBot.Infrastructure.Vts;

/// <summary>
/// Hashes every VTS bridge token stored as plain text, at every startup (SQLite has no SHA-256 for a SQL
/// backfill). A matching hash is left alone; a stale one is corrected.
/// </summary>
public sealed class VtsBridgeTokenBackfillSeeder(IApplicationDbContext db) : ISeeder
{
    public int Order => 960;

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await BridgeTokenSeal.BackfillAsync(db.VtsConnections.IgnoreQueryFilters(), ct))
            await db.SaveChangesAsync(ct);
    }
}
