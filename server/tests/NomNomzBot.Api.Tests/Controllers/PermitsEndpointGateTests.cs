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
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves what a permit given through the endpoint does, with the real permit service, role resolver and action
/// gate: the person may do that one action, and may not after the permit is taken back.
/// </summary>
public sealed class PermitsEndpointGateTests
{
    private const string Capability = "channel:title:write";

    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000d01");
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-000000000d02");
    private static readonly Guid Target = Guid.Parse("0192a000-0000-7000-8000-000000000d03");

    private static async Task<(
        PermitsController Controller,
        IActionAuthorizationService Gate,
        ApiTestDbContext Db
    )> BuildAsync()
    {
        ApiTestDbContext db = ApiTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Owner,
                TwitchChannelId = "12345",
                Name = "owned",
                NameNormalized = "owned",
                IsOnboarded = true,
            }
        );
        db.ActionDefinitions.Add(
            new()
            {
                ActionKey = Capability,
                Plane = AuthPlane.Management,
                DefaultLevel = 40,
                FloorLevel = 30,
                FloorTier = DangerTier.Low,
                IsGrantableViaPermit = true,
            }
        );
        await db.SaveChangesAsync();

        IEventBus eventBus = Substitute.For<IEventBus>();
        RoleResolver resolver = new(
            db,
            TimeProvider.System,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        ICurrentUserService caller = Substitute.For<ICurrentUserService>();
        caller.UserId.Returns(Owner.ToString());

        return (
            new(new PermitService(db, resolver, eventBus, TimeProvider.System), caller),
            new ActionAuthorizationService(db, resolver, eventBus, TimeProvider.System),
            db
        );
    }

    [Fact]
    public async Task A_capability_given_through_the_endpoint_passes_the_gate_until_it_is_taken_back()
    {
        (PermitsController controller, IActionAuthorizationService gate, ApiTestDbContext db) =
            await BuildAsync();
        await using ApiTestDbContext owned = db;
        (await gate.AuthorizeActionAsync(Target, Channel, Capability)).Value.Should().BeFalse();

        IActionResult granted = await controller.GrantCapability(
            Channel.ToString(),
            new(Target, Capability, null, null),
            default
        );

        granted.Should().BeOfType<OkObjectResult>();
        (await gate.AuthorizeActionAsync(Target, Channel, Capability)).Value.Should().BeTrue();

        await controller.Revoke(Channel.ToString(), Target, Capability, default);

        (await gate.AuthorizeActionAsync(Target, Channel, Capability)).Value.Should().BeFalse();
    }

    [Fact]
    public async Task The_endpoint_makes_nobody_a_second_Broadcaster()
    {
        (PermitsController controller, IActionAuthorizationService gate, ApiTestDbContext db) =
            await BuildAsync();
        await using ApiTestDbContext owned = db;

        IActionResult granted = await controller.GrantRole(
            Channel.ToString(),
            new(Target, ManagementRole.Broadcaster, null, null),
            default
        );

        granted.Should().NotBeOfType<OkObjectResult>();
        db.PermitGrants.Should().BeEmpty();
        (await gate.AuthorizeActionAsync(Target, Channel, Capability)).Value.Should().BeFalse();
    }
}
