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
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Moderation.ViewerContentPurge;

/// <summary>The dashboard toggle writes the same stored value the timeout purge reads.</summary>
public sealed class ViewerContentPurgeSettingsTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000a101");
    private static readonly Guid OtherChannel = Guid.Parse("0192d000-0000-7000-8000-00000000a102");

    [Fact]
    public async Task The_toggle_changes_the_stored_value_for_that_channel_only()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ViewerContentPurgeSettings sut = new(db);

        (await sut.PurgeOnTimeoutAsync(Channel)).Should().BeFalse();

        await sut.SetPurgeOnTimeoutAsync(Channel, true);

        (await sut.PurgeOnTimeoutAsync(Channel)).Should().BeTrue();
        (await sut.PurgeOnTimeoutAsync(OtherChannel)).Should().BeFalse();
        (
            await db
                .Configurations.Where(c =>
                    c.BroadcasterId == Channel
                    && c.Key == ViewerContentPurgeSettings.PurgeOnTimeoutKey
                )
                .Select(c => c.Value)
                .SingleAsync()
        )
            .Should()
            .Be("true");
    }

    [Fact]
    public async Task Turning_it_off_again_updates_the_one_row_and_adds_no_second()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        ViewerContentPurgeSettings sut = new(db);

        await sut.SetPurgeOnTimeoutAsync(Channel, true);
        await sut.SetPurgeOnTimeoutAsync(Channel, false);

        (await sut.PurgeOnTimeoutAsync(Channel)).Should().BeFalse();
        (
            await db.Configurations.CountAsync(c =>
                c.BroadcasterId == Channel && c.Key == ViewerContentPurgeSettings.PurgeOnTimeoutKey
            )
        )
            .Should()
            .Be(1);
    }
}
