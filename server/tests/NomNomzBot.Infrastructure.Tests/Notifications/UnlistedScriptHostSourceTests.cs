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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Infrastructure.Notifications.Sources;
using NomNomzBot.Infrastructure.Tests.CustomCode;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// WP-XTR-06 owner notice: a saved script that calls a host its channel has not listed gets refused at run time, so
/// the owner inbox shows one item per channel and host, naming the host and every script that calls it. Listing
/// the host ends the item.
/// </summary>
public sealed class UnlistedScriptHostSourceTests
{
    private static readonly Guid ChannelA = ScriptFetchHostAuditTests.ChannelA;

    [Fact]
    public async Task One_item_per_host_names_the_host_and_every_script_that_calls_it()
    {
        AuthDbContext db = await ScriptFetchHostAuditTests.SeedAsync();
        ScriptFetchHostAuditTests.AddScript(
            db,
            ChannelA,
            "forecast",
            "await fetch('https://api.weather.example/week');"
        );
        await db.SaveChangesAsync();

        Result<List<ActionRequiredItemDto>> result = await new UnlistedScriptHostSource(
            db
        ).GetItemsAsync(ChannelA, new HashSet<string>());

        result.Value.Should().ContainSingle();
        ActionRequiredItemDto item = result.Value[0];
        item.Id.Should().Be("script-host-unlisted:api.weather.example");
        item.Parameters["host"].Should().Be("api.weather.example");
        item.Parameters["scripts"].Should().Be("forecast, weather");
        item.Count.Should().Be(2);
        item.DeepLinkRoute.Should().Be("webhooks");
    }

    [Fact]
    public async Task Listing_the_host_or_dismissing_the_item_ends_it()
    {
        AuthDbContext db = await ScriptFetchHostAuditTests.SeedAsync();
        UnlistedScriptHostSource source = new(db);

        (
            await source.GetItemsAsync(
                ChannelA,
                new HashSet<string> { "script-host-unlisted:api.weather.example" }
            )
        )
            .Value.Should()
            .BeEmpty();

        db.HttpEgressAllowlists.Add(
            new()
            {
                BroadcasterId = ChannelA,
                Fqdn = "api.weather.example",
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();

        (await source.GetItemsAsync(ChannelA, new HashSet<string>())).Value.Should().BeEmpty();
    }
}
