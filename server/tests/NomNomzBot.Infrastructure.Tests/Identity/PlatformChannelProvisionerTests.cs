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
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Content.Billing;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves per-platform channel provisioning (combined-chat item 6): a streamer's YouTube/Kick presence gets its
/// OWN tenant <c>Channel</c> row (Provider + ExternalChannelId, no Twitch id), created once and reused thereafter
/// for the same <c>(provider, externalId)</c>, inheriting the owner's primary-channel deployment mode + tier so
/// it does not silently default to a different profile, and truncating an over-long platform title to the Name cap.
/// </summary>
public sealed class PlatformChannelProvisionerTests
{
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");

    private static void SeedOwnerTwitchChannel(AuthDbContext db, string tier)
    {
        db.Channels.Add(
            new()
            {
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.Twitch,
                TwitchChannelId = "tw123",
                ExternalChannelId = "tw123",
                Name = "streamer",
                NameNormalized = "streamer",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = tier,
            }
        );
    }

    [Fact]
    public async Task Creates_a_platform_channel_inheriting_the_owner_profile()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        SeedOwnerTwitchChannel(db, tier: "pro");
        await db.SaveChangesAsync();
        PlatformChannelProvisioner sut = new(db, new(DeploymentMode.Saas), TimeProvider.System);

        Guid? id = await sut.GetOrCreateAsync(
            Owner,
            AuthEnums.Platform.YouTube,
            "UCyt",
            "My YT Channel"
        );

        Channel created = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);
        created.Id.Should().NotBeEmpty();
        id.Should().Be(created.Id);
        created.OwnerUserId.Should().Be(Owner);
        created.ExternalChannelId.Should().Be("UCyt");
        created.Name.Should().Be("My YT Channel");
        created.TwitchChannelId.Should().BeNull();
        created.IsOnboarded.Should().BeTrue();
        // Inherited from the owner's Twitch channel, NOT the "free" fallback — proves the profile is read.
        created.BillingTierKey.Should().Be("pro");
    }

    [Fact]
    public async Task A_suspended_owner_gets_a_suspended_platform_channel_on_the_same_plan()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await new BillingTierSeeder(db).SeedAsync();
        SeedOwnerTwitchChannel(db, tier: "pro");
        await db.SaveChangesAsync();
        DateTime suspendedAt = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
        Channel main = await db.Channels.SingleAsync();
        main.Status = AuthEnums.ChannelStatus.Suspended;
        main.SuspendedAt = suspendedAt;
        main.SuspendedReason = "Spam";
        BillingTier pro = await db.BillingTiers.SingleAsync(tier => tier.Key == "pro");
        db.Subscriptions.Add(
            new()
            {
                BroadcasterId = main.Id,
                TierId = pro.Id,
                Status = SubscriptionStatus.Active,
                StripeSubscriptionId = "sub_main",
            }
        );
        await db.SaveChangesAsync();
        PlatformChannelProvisioner sut = new(db, new(DeploymentMode.Saas), TimeProvider.System);

        Guid? id = await sut.GetOrCreateAsync(Owner, AuthEnums.Platform.Kick, "kick1", "My Kick");

        Channel created = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(channel => channel.Provider == AuthEnums.Platform.Kick);
        id.Should().Be(created.Id);
        created.Status.Should().Be(AuthEnums.ChannelStatus.Suspended);
        created.SuspendedAt.Should().Be(suspendedAt);
        created.SuspendedReason.Should().Be("Spam");
        Subscription plan = await db
            .Subscriptions.IgnoreQueryFilters()
            .SingleAsync(row => row.BroadcasterId == created.Id);
        plan.TierId.Should().Be(pro.Id);
        plan.Status.Should().Be(SubscriptionStatus.Active);
        plan.StripeSubscriptionId.Should().BeNull("only the main channel is charged");
    }

    [Fact]
    public async Task Is_idempotent_returning_the_same_tenant_for_the_same_provider_and_id()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        PlatformChannelProvisioner sut = new(db, new(DeploymentMode.Saas), TimeProvider.System);

        Guid? first = await sut.GetOrCreateAsync(
            Owner,
            AuthEnums.Platform.YouTube,
            "UCyt",
            "My YT"
        );
        Guid? second = await sut.GetOrCreateAsync(
            Owner,
            AuthEnums.Platform.YouTube,
            "UCyt",
            "My YT renamed"
        );

        second.Should().Be(first);
        (
            await db
                .Channels.IgnoreQueryFilters()
                .CountAsync(c => c.Provider == AuthEnums.Platform.YouTube)
        )
            .Should()
            .Be(1);
    }

    [Fact]
    public async Task Truncates_a_display_name_longer_than_the_name_cap()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        PlatformChannelProvisioner sut = new(db, new(DeploymentMode.Saas), TimeProvider.System);
        string longName = new('a', 40);

        await sut.GetOrCreateAsync(Owner, AuthEnums.Platform.YouTube, "UCyt", longName);

        Channel created = await db
            .Channels.IgnoreQueryFilters()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.YouTube);
        created.Name.Length.Should().Be(25);
        created.NameNormalized.Should().Be(created.Name.ToLowerInvariant());
    }
}
