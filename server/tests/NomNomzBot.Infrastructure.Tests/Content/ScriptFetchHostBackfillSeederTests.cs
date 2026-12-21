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
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Content.CustomCode;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.Tests.CustomCode;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Content;

/// <summary>
/// WP-XTR-06 backfill: before script web calls obey the allowed-hosts list, every host a saved script calls goes on
/// its own channel's list, so no working script breaks. A host the streamer switched off stays off. It runs once:
/// a script saved later with a new host is refused and raised, not silently listed.
/// </summary>
public sealed class ScriptFetchHostBackfillSeederTests
{
    private static readonly Guid ChannelA = ScriptFetchHostAuditTests.ChannelA;
    private static readonly Guid ChannelB = ScriptFetchHostAuditTests.ChannelB;

    [Fact]
    public async Task Lists_each_called_host_on_its_own_channel_and_leaves_a_switched_off_host_off()
    {
        AuthDbContext db = await ScriptFetchHostAuditTests.SeedAsync();

        await new ScriptFetchHostBackfillSeeder(db).SeedAsync();

        List<HttpEgressAllowlist> rows = await db
            .HttpEgressAllowlists.IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync();
        rows.Select(row => (row.BroadcasterId, row.Fqdn, row.IsEnabled))
            .Should()
            .BeEquivalentTo([
                (ChannelA, "listed.example", true),
                (ChannelA, "api.weather.example", true),
                (ChannelB, "jokes.example", false),
                (ChannelB, "api.weather.example", true),
            ]);
        (await new ScriptFetchHostAudit(db).FindUnlistedAsync(CancellationToken.None))
            .Select(found => (found.BroadcasterId, found.Host))
            .Should()
            .BeEquivalentTo([(ChannelB, "jokes.example")]);
    }

    [Fact]
    public async Task A_second_run_adds_nothing_even_for_a_script_saved_after_the_first()
    {
        AuthDbContext db = await ScriptFetchHostAuditTests.SeedAsync();
        await new ScriptFetchHostBackfillSeeder(db).SeedAsync();
        int rowsAfterFirst = await db.HttpEgressAllowlists.IgnoreQueryFilters().CountAsync();
        ScriptFetchHostAuditTests.AddScript(
            db,
            ChannelA,
            "later",
            "await fetch('https://new.example/x');"
        );
        await db.SaveChangesAsync();

        await new ScriptFetchHostBackfillSeeder(db).SeedAsync();

        (await db.HttpEgressAllowlists.IgnoreQueryFilters().CountAsync())
            .Should()
            .Be(rowsAfterFirst);
    }
}
