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

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Tests.Authentication;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Api.Tests.LiveAccess;

/// <summary>An operator's act-as connection closes when the support access it runs on ends.</summary>
public sealed class SupportAccessEndTests : IAsyncLifetime
{
    private static readonly Guid SupportGrant = Guid.Parse("0192c000-0000-7000-8000-00000000e001");

    private LiveAccessHost _live = null!;

    public async Task InitializeAsync()
    {
        _live = await LiveAccessHost.StartAsync();
        await _live.Host.SeedAsync(db =>
        {
            IamRole support = new() { Name = "platform-support", IsSystem = true };
            db.IamRoles.Add(support);
            db.IamPrincipals.Add(
                new()
                {
                    Id = ActAsTestHost.AdminPrincipalId,
                    UserId = LiveAccessHost.Admin,
                    Name = "platform_admin",
                    IsActive = true,
                }
            );
            db.IamRoleAssignments.Add(
                new()
                {
                    Id = SupportGrant,
                    PrincipalId = ActAsTestHost.AdminPrincipalId,
                    RoleId = support.Id,
                    ScopeChannelId = LiveAccessHost.OwnerChannel,
                    ExpiresAt = DateTime.UtcNow.AddHours(4),
                    Reason = "support ticket",
                }
            );
            return Task.CompletedTask;
        });
    }

    public async Task DisposeAsync() => await _live.DisposeAsync();

    [Fact]
    public async Task Revoking_the_support_access_closes_the_act_as_connection()
    {
        await using HubTestClient client = await _live.DashboardAsync(await ActAsTokenAsync());
        await client.InvokeAsync("JoinChannel", LiveAccessHost.OwnerChannel.ToString());

        await _live.Host.SeedAsync(async db =>
        {
            IamRoleAssignment grant = await db.IamRoleAssignments.SingleAsync(a =>
                a.Id == SupportGrant
            );
            grant.RevokedAt = DateTime.UtcNow;
        });

        await client.ShouldBeClosedByServerAsync();
    }

    private async Task<string> ActAsTokenAsync()
    {
        using HttpRequestMessage request = new(
            HttpMethod.Post,
            $"/api/v1/admin/users/{LiveAccessHost.Owner}/impersonate"
        );
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            await _live.TokenAsync(LiveAccessHost.Admin, LiveAccessHost.AdminChannel)
        );
        request.Content = JsonContent.Create(
            new ImpersonateUserRequest(SupportGrant, "support ticket")
        );
        HttpResponseMessage response = await _live.Host.Client.SendAsync(request);
        string body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        return JsonNode.Parse(body)!["data"]!["accessToken"]!.GetValue<string>();
    }
}
