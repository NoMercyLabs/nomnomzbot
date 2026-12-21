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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Domain.Obs.Entities;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Platform.Security;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>A bridge token saved before the hash existed gets its hash at startup, so the source keeps connecting.</summary>
public sealed class ObsBridgeTokenBackfillSeederTests
{
    [Fact]
    public async Task A_plain_token_gets_its_hash_and_a_stale_hash_is_corrected()
    {
        await using ObsTestDbContext db = ObsTestDbContext.New();
        db.ObsConnections.AddRange(
            new ObsConnection
            {
                BroadcasterId = Guid.CreateVersion7(),
                BridgeToken = "before-deploy",
            },
            new ObsConnection
            {
                BroadcasterId = Guid.CreateVersion7(),
                BridgeToken = "rotated-by-old-version",
                BridgeTokenHash = BridgeTokenSeal.Hash("older-token"),
            },
            new ObsConnection { BroadcasterId = Guid.CreateVersion7() }
        );
        await db.SaveChangesAsync();

        await new ObsBridgeTokenBackfillSeeder(db).SeedAsync();

        List<ObsConnection> rows = await db.ObsConnections.AsNoTracking().ToListAsync();
        rows.Single(row => row.BridgeToken == "before-deploy")
            .BridgeTokenHash.Should()
            .Be(BridgeTokenSeal.Hash("before-deploy"));
        rows.Single(row => row.BridgeToken == "rotated-by-old-version")
            .BridgeTokenHash.Should()
            .Be(BridgeTokenSeal.Hash("rotated-by-old-version"));
        rows.Single(row => row.BridgeToken is null).BridgeTokenHash.Should().BeNull();
    }
}
