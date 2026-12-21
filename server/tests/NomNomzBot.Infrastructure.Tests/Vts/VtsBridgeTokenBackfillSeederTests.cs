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
using NomNomzBot.Domain.Vts.Entities;
using NomNomzBot.Infrastructure.Platform.Security;
using NomNomzBot.Infrastructure.Vts;

namespace NomNomzBot.Infrastructure.Tests.Vts;

/// <summary>A VTS bridge token saved before the hash existed gets its hash at startup.</summary>
public sealed class VtsBridgeTokenBackfillSeederTests
{
    [Fact]
    public async Task A_plain_token_gets_its_hash_and_a_row_without_a_token_stays_empty()
    {
        await using VtsTestDbContext db = VtsTestDbContext.New();
        db.VtsConnections.AddRange(
            new VtsConnection
            {
                BroadcasterId = Guid.CreateVersion7(),
                BridgeToken = "before-deploy",
            },
            new VtsConnection { BroadcasterId = Guid.CreateVersion7() }
        );
        await db.SaveChangesAsync();

        await new VtsBridgeTokenBackfillSeeder(db).SeedAsync();

        List<VtsConnection> rows = await db.VtsConnections.AsNoTracking().ToListAsync();
        rows.Single(row => row.BridgeToken == "before-deploy")
            .BridgeTokenHash.Should()
            .Be(BridgeTokenSeal.Hash("before-deploy"));
        rows.Single(row => row.BridgeToken is null).BridgeTokenHash.Should().BeNull();
    }
}
