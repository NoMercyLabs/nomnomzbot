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

using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Hubs;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity.Entities;
using NSubstitute;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>An open admin connection closes when platform admin access ends.</summary>
public sealed class AdminAccessEndTests : IAsyncLifetime
{
    private LiveAccessHost _live = null!;

    public async Task InitializeAsync() => _live = await LiveAccessHost.StartAsync();

    public async Task DisposeAsync() => await _live.DisposeAsync();

    [Fact]
    public async Task Taking_away_the_platform_admin_mark_closes_the_connection()
    {
        await using HubTestClient client = await ConnectedAdminAsync();

        await _live.Host.SeedAsync(async db =>
        {
            User admin = await db.Users.SingleAsync(u => u.Id == LiveAccessHost.Admin);
            admin.IsPlatformPrincipal = false;
        });

        await client.ShouldBeClosedByServerAsync();
    }

    [Fact]
    public async Task Taking_away_the_permission_closes_the_connection()
    {
        await using HubTestClient client = await ConnectedAdminAsync();

        IPlatformIamService iam = _live.Host.Services.GetRequiredService<IPlatformIamService>();
        iam.AuthorizePlatformAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<Guid?>(),
                Arg.Any<bool>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>(),
                Arg.Any<string?>()
            )
            .Returns(Result.Success(false));
        await _live.Host.SeedAsync(async db =>
        {
            IamRole role = new() { Name = "platform-admin", IsSystem = true };
            db.IamRoles.Add(role);
            db.IamPrincipals.Add(
                new()
                {
                    Id = Authentication.ActAsTestHost.AdminPrincipalId,
                    UserId = LiveAccessHost.Admin,
                    Name = "platform_admin",
                    IsActive = true,
                }
            );
            db.IamRoleAssignments.Add(
                new()
                {
                    PrincipalId = Authentication.ActAsTestHost.AdminPrincipalId,
                    RoleId = role.Id,
                    RevokedAt = DateTime.UtcNow,
                }
            );
            await Task.CompletedTask;
        });

        await client.ShouldBeClosedByServerAsync();
    }

    [Fact]
    public async Task A_change_that_leaves_admin_access_keeps_the_connection()
    {
        await using HubTestClient client = await ConnectedAdminAsync();

        await _live.Host.SeedAsync(async db =>
        {
            User admin = await db.Users.SingleAsync(u => u.Id == LiveAccessHost.Admin);
            admin.DisplayName = "renamed";
        });
        _live.Time.Advance(TimeSpan.FromSeconds(15));

        await _live
            .Host.Services.GetRequiredService<IHubContext<AdminHub>>()
            .Clients.All.SendAsync("Sentinel");
        (await client.NextPushAsync()).Target.Should().Be("Sentinel");
    }

    private async Task<HubTestClient> ConnectedAdminAsync()
    {
        HubTestClient client = await HubTestClient.ConnectAsync(
            _live.Host.Server,
            "/hubs/admin",
            await _live.TokenAsync(LiveAccessHost.Admin, LiveAccessHost.AdminChannel)
        );
        await client.ReadyAsync();
        return client;
    }
}
