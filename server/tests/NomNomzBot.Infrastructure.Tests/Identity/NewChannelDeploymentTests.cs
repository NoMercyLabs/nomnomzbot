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
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Billing;
using NomNomzBot.Infrastructure.Content.Billing;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Tests.Billing;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>A new channel on a self-hosted bot has no limits; an install that gives plans keeps hosted channels.</summary>
public sealed class NewChannelDeploymentTests
{
    private static readonly OAuthCallbackDto Callback = new() { Code = "auth-code" };
    private static readonly AuthContextDto Context = new("web", "127.0.0.1", "test-agent");

    private readonly AuthDbContext _db = AuthTestBuilder.NewContext();

    [Fact]
    public async Task A_sign_in_on_a_self_hosted_bot_makes_a_channel_without_limits()
    {
        await new BillingTierSeeder(_db).SeedAsync();
        await _db.SaveChangesAsync();

        Channel channel = await SignInAsync();

        channel.DeploymentMode.Should().Be(AuthEnums.DeploymentMode.SelfHostFull);
        BillingTierService tiers = new(_db, TimeProvider.System, TestTiers.Unsubscribed());
        EntitlementDto entitlement = (await tiers.GetEntitlementAsync(channel.Id)).Value;
        entitlement.Limits.Should().NotBeEmpty();
        entitlement.Limits.Values.Should().AllSatisfy(limit => limit.Should().Be(-1));
    }

    [Fact]
    public async Task A_sign_in_on_an_install_that_gave_a_gift_makes_a_hosted_channel()
    {
        await GiveSomeoneAGiftAsync();

        Channel channel = await SignInAsync();

        channel.DeploymentMode.Should().Be(AuthEnums.DeploymentMode.Saas);
    }

    [Theory]
    [InlineData(false, AuthEnums.DeploymentMode.SelfHostLite)]
    [InlineData(true, AuthEnums.DeploymentMode.Saas)]
    public async Task A_first_youtube_channel_follows_the_install(bool gaveAGift, string expected)
    {
        if (gaveAGift)
            await GiveSomeoneAGiftAsync();

        await new PlatformChannelProvisioner(
            _db,
            new(DeploymentMode.SelfHostLite),
            TimeProvider.System
        ).GetOrCreateAsync(Guid.CreateVersion7(), AuthEnums.Platform.YouTube, "UCnew", "New");

        Channel channel = await _db.Channels.IgnoreQueryFilters().SingleAsync();
        channel.DeploymentMode.Should().Be(expected);
    }

    private async Task<Channel> SignInAsync()
    {
        AuthService auth = AuthServiceReAuthOnboardingRepublishTests.Build(
            _db,
            new RecordingEventBus()
        );
        (await auth.HandleTwitchCallbackAsync(Callback, Context)).IsSuccess.Should().BeTrue();
        return await _db.Channels.AsNoTracking().SingleAsync();
    }

    private async Task GiveSomeoneAGiftAsync()
    {
        _db.EntitlementGrants.Add(
            new()
            {
                BroadcasterId = Guid.CreateVersion7(),
                GrantedTierId = Guid.CreateVersion7(),
                Reason = "A gift",
                IssuedAt = DateTime.UtcNow,
            }
        );
        await _db.SaveChangesAsync();
    }
}
