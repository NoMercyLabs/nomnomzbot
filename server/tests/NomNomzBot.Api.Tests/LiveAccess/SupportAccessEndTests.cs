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
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>An operator's act-as connection closes when the support access it runs on ends.</summary>
public sealed class SupportAccessEndTests : IAsyncLifetime
{
    private LiveAccessHost _live = null!;

    public async Task InitializeAsync()
    {
        _live = await LiveAccessHost.StartAsync();
        await _live.GrantSupportAccessAsync();
    }

    public async Task DisposeAsync() => await _live.DisposeAsync();

    [Fact]
    public async Task Revoking_the_support_access_closes_the_act_as_connection()
    {
        await using HubTestClient client = await _live.DashboardAsync(
            await _live.ActAsOwnerTokenAsync()
        );
        await client.InvokeAsync("JoinChannel", LiveAccessHost.OwnerChannel.ToString());

        await _live.Host.SeedAsync(async db =>
        {
            IamRoleAssignment grant = await db.IamRoleAssignments.SingleAsync(a =>
                a.Id == LiveAccessHost.SupportGrant
            );
            grant.RevokedAt = DateTime.UtcNow;
        });

        await client.ShouldBeClosedByServerAsync();
    }
}
