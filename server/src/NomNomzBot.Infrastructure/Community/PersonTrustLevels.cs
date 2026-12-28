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
using NomNomzBot.Application.Community;
using NomNomzBot.Domain.Platform.Entities;

namespace NomNomzBot.Infrastructure.Community;

/// <summary>Writes the trust level a channel gives a person, for the People page and for a pipeline step.</summary>
public static class PersonTrustLevels
{
    public static async Task SetTrustLevelAsync(
        this IApplicationDbContext db,
        Guid broadcasterId,
        string platform,
        string platformUserId,
        string level,
        CancellationToken ct = default
    )
    {
        string key = PersonConfigKeys.Trust(platform, platformUserId);
        Configuration? stored = await db.Configurations.FirstOrDefaultAsync(
            setting => setting.BroadcasterId == broadcasterId && setting.Key == key,
            ct
        );
        if (stored is null)
        {
            stored = new() { BroadcasterId = broadcasterId, Key = key };
            db.Configurations.Add(stored);
        }

        stored.Value = level;
        await db.SaveChangesAsync(ct);
    }
}
