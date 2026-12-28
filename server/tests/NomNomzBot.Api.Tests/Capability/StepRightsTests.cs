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
using NomNomzBot.Api.Tests.Authentication;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.Content.Identity;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// A key with picked steps runs a step only while its maker holds the rights of that step. A step without a right
/// could never be picked, and a right that viewers hold would let a key outlive the role of its maker.
/// </summary>
public sealed class StepRightsTests
{
    private const int ModeratorLevel = 10;

    [Fact]
    public void Every_registered_step_names_the_rights_it_needs()
    {
        CapabilityContainer
            .RegisteredActionTypes()
            .Where(step => StepRights.Of(step).Count == 0)
            .Should()
            .BeEmpty("a new step needs a line in StepRights, or no key can ever run it");
    }

    [Fact]
    public async Task Every_right_in_the_table_is_seeded_and_starts_at_moderator_or_higher()
    {
        await using ActAsTestHost host = await ActAsTestHost.StartAsync(Guid.Empty, _ => { });
        Dictionary<string, int> levels = [];
        await host.SeedAsync(async db =>
        {
            await new ActionDefinitionSeeder(db).SeedAsync();
            await db.SaveChangesAsync();
            foreach (ActionDefinition action in await db.ActionDefinitions.ToListAsync())
                levels[action.ActionKey] = action.DefaultLevel;
        });

        StepRights
            .AllRights.Where(right => levels.GetValueOrDefault(right) < ModeratorLevel)
            .Should()
            .BeEmpty("an unknown right is never held, and a viewer right protects nothing");
    }
}
