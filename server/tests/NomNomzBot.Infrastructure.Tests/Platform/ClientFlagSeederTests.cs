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
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Infrastructure.Content.Platform;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>
/// Proves every client-visible flag exists after startup, off, so the operator can switch it on per channel
/// from the Feature flags page, and that a restart never undoes what the operator set.
/// </summary>
public sealed class ClientFlagSeederTests
{
    [Fact]
    public async Task A_new_install_has_every_client_visible_flag_switched_off()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();

        await new ClientFlagSeeder(db).SeedAsync();
        await db.SaveChangesAsync();

        List<FeatureFlag> flags = await db.FeatureFlags.ToListAsync();
        flags.Select(f => f.Key).Should().BeEquivalentTo(ClientVisibleFlags.Keys);
        flags.Should().OnlyContain(f => !f.IsEnabledGlobally && f.RolloutPercentage == 100);
    }

    [Fact]
    public async Task A_restart_keeps_the_operators_choice_and_adds_no_second_row()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await new ClientFlagSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
        FeatureFlag flag = await db.FeatureFlags.SingleAsync(f =>
            f.Key == ClientVisibleFlags.VisualEditor
        );
        flag.IsEnabledGlobally = true;
        await db.SaveChangesAsync();

        await new ClientFlagSeeder(db).SeedAsync();
        await db.SaveChangesAsync();

        List<FeatureFlag> flags = await db.FeatureFlags.ToListAsync();
        flags.Should().ContainSingle(f => f.Key == ClientVisibleFlags.VisualEditor);
        flags.Single().IsEnabledGlobally.Should().BeTrue();
    }
}
