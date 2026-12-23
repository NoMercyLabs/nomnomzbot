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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Infrastructure.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves <c>!permit</c> / <c>!unpermit</c> (roles-permissions §3.6): role grants honor no-escalation;
/// capability grants are default-deny (must be permit-grantable) AND no-escalation (the grantor must hold the
/// action); a granted role/capability actually lifts the target's resolved access; revoke removes matching
/// grants; and the expiry sweep revokes only past-due grants.
/// </summary>
public sealed class PermitServiceTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000a00");
    private static readonly Guid Owner = Guid.Parse("0192a000-0000-7000-8000-000000000a01");
    private static readonly Guid Mod = Guid.Parse("0192a000-0000-7000-8000-000000000a02");
    private static readonly Guid Target = Guid.Parse("0192a000-0000-7000-8000-000000000a03");
    private static readonly DateTimeOffset Now = new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero);

    private static (
        PermitService Sut,
        AuthDbContext Db,
        RecordingEventBus Bus,
        RoleResolver Resolver
    ) Build()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        RecordingEventBus bus = new();
        FakeTimeProvider clock = new(Now);
        RoleResolver resolver = new(
            db,
            clock,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        PermitService sut = new(db, resolver, bus, clock);
        return (sut, db, bus, resolver);
    }

    private static void SeedMembership(AuthDbContext db, Guid userId, ManagementRole role) =>
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = userId,
                ManagementRole = role,
                LevelValue = role.ToLevel(),
                Source = MembershipSource.TwitchBadge,
                GrantedAt = Now.UtcDateTime,
            }
        );

    private static void SeedAction(AuthDbContext db, string key, int floor, bool grantable) =>
        db.ActionDefinitions.Add(
            new()
            {
                ActionKey = key,
                Plane = AuthPlane.Management,
                DefaultLevel = floor,
                FloorLevel = floor,
                FloorTier = grantable ? DangerTier.Low : DangerTier.Critical,
                IsGrantableViaPermit = grantable,
            }
        );

    [Fact]
    public async Task GrantRole_blocks_escalation_above_the_grantor()
    {
        (PermitService sut, AuthDbContext db, _, _) = Build();
        SeedMembership(db, Mod, ManagementRole.Moderator); // 10
        await db.SaveChangesAsync();

        Result<PermitGrantDto> result = await sut.GrantRoleAsync(
            Channel,
            Target,
            ManagementRole.Editor, // 30
            Mod,
            expiresAt: null,
            reason: null
        );

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task GrantRole_succeeds_lifts_the_target_and_emits()
    {
        (PermitService sut, AuthDbContext db, RecordingEventBus bus, RoleResolver resolver) =
            Build();
        SeedMembership(db, Owner, ManagementRole.Broadcaster); // 40
        await db.SaveChangesAsync();

        Result<PermitGrantDto> result = await sut.GrantRoleAsync(
            Channel,
            Target,
            ManagementRole.Editor,
            Owner,
            expiresAt: null,
            reason: "guest editor"
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.GrantedRole.Should().Be(ManagementRole.Editor);
        (await resolver.ResolveEffectiveLevelAsync(Target, Channel)).Value.Should().Be(30);
        bus.Published.OfType<PermitGrantedEvent>()
            .Single()
            .GrantedRole.Should()
            .Be(ManagementRole.Editor);
    }

    [Fact]
    public async Task GrantCapability_default_denies_a_non_grantable_action()
    {
        (PermitService sut, AuthDbContext db, _, _) = Build();
        SeedMembership(db, Owner, ManagementRole.Broadcaster);
        SeedAction(db, "roles:manage", floor: 40, grantable: false);
        await db.SaveChangesAsync();

        Result<PermitGrantDto> result = await sut.GrantCapabilityAsync(
            Channel,
            Target,
            "roles:manage",
            Owner,
            expiresAt: null,
            reason: null
        );

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task GrantCapability_blocks_a_grantor_who_does_not_hold_the_action()
    {
        (PermitService sut, AuthDbContext db, _, _) = Build();
        SeedMembership(db, Mod, ManagementRole.Moderator); // 10
        SeedAction(db, "economy:config:write", floor: 30, grantable: true); // Mod (10) doesn't clear it
        await db.SaveChangesAsync();

        Result<PermitGrantDto> result = await sut.GrantCapabilityAsync(
            Channel,
            Target,
            "economy:config:write",
            Mod,
            expiresAt: null,
            reason: null
        );

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task GrantCapability_succeeds_and_lifts_the_target_for_that_action()
    {
        (PermitService sut, AuthDbContext db, _, RoleResolver resolver) = Build();
        SeedMembership(db, Owner, ManagementRole.Broadcaster);
        SeedAction(db, "economy:config:read", floor: 10, grantable: true);
        await db.SaveChangesAsync();

        (await resolver.HasCapabilityAsync(Target, Channel, "economy:config:read"))
            .Value.Should()
            .BeFalse();

        Result<PermitGrantDto> result = await sut.GrantCapabilityAsync(
            Channel,
            Target,
            "economy:config:read",
            Owner,
            expiresAt: null,
            reason: null
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.CapabilityActionKey.Should().Be("economy:config:read");
        (await resolver.HasCapabilityAsync(Target, Channel, "economy:config:read"))
            .Value.Should()
            .BeTrue();
    }

    [Fact]
    public async Task Revoke_by_role_removes_the_grant_and_lowers_the_target()
    {
        (PermitService sut, AuthDbContext db, _, RoleResolver resolver) = Build();
        SeedMembership(db, Owner, ManagementRole.Broadcaster);
        await db.SaveChangesAsync();
        await sut.GrantRoleAsync(Channel, Target, ManagementRole.Editor, Owner, null, null);
        (await resolver.ResolveEffectiveLevelAsync(Target, Channel)).Value.Should().Be(30);

        Result result = await sut.RevokeAsync(Channel, Target, "Editor", Owner);

        result.IsSuccess.Should().BeTrue();
        (await resolver.ResolveEffectiveLevelAsync(Target, Channel)).Value.Should().Be(0);
    }

    private static void SeedOwnedChannel(AuthDbContext db) =>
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

    [Theory]
    [InlineData(ManagementRole.Broadcaster)]
    [InlineData((ManagementRole)99)]
    public async Task GrantRole_refuses_a_role_that_nobody_can_be_given_even_from_the_owner(
        ManagementRole role
    )
    {
        (PermitService sut, AuthDbContext db, RecordingEventBus bus, RoleResolver resolver) =
            Build();
        SeedOwnedChannel(db);
        await db.SaveChangesAsync();

        Result<PermitGrantDto> result = await sut.GrantRoleAsync(
            Channel,
            Target,
            role,
            Owner,
            expiresAt: null,
            reason: null
        );

        result.IsSuccess.Should().BeFalse();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
        db.PermitGrants.Should().BeEmpty();
        bus.Published.Should().BeEmpty();
        (await resolver.ResolveEffectiveLevelAsync(Target, Channel)).Value.Should().Be(0);
    }

    [Theory]
    [InlineData("mod", ManagementRole.Moderator)]
    [InlineData("MODERATOR", ManagementRole.Moderator)]
    [InlineData("supermod", ManagementRole.LeadModerator)]
    [InlineData("leadmod", ManagementRole.LeadModerator)]
    [InlineData("LeadModerator", ManagementRole.LeadModerator)]
    [InlineData("editor", ManagementRole.Editor)]
    public async Task Revoke_takes_a_role_back_by_every_name_that_grants_it(
        string name,
        ManagementRole role
    )
    {
        (PermitService sut, AuthDbContext db, RecordingEventBus bus, RoleResolver resolver) =
            Build();
        SeedOwnedChannel(db);
        await db.SaveChangesAsync();
        await sut.GrantRoleAsync(Channel, Target, role, Owner, null, null);

        Result result = await sut.RevokeAsync(Channel, Target, name, Owner);

        result.IsSuccess.Should().BeTrue();
        (await resolver.ResolveEffectiveLevelAsync(Target, Channel)).Value.Should().Be(0);
        bus.Published.OfType<PermitRevokedEvent>().Should().ContainSingle();
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("editor")]
    [InlineData("economy:config:read")]
    public async Task Revoke_that_matches_no_grant_says_not_found_and_leaves_the_others(string name)
    {
        (PermitService sut, AuthDbContext db, RecordingEventBus bus, _) = Build();
        SeedOwnedChannel(db);
        SeedAction(db, "economy:config:read", floor: 10, grantable: true);
        await db.SaveChangesAsync();
        await sut.GrantRoleAsync(Channel, Target, ManagementRole.Moderator, Owner, null, null);

        Result result = await sut.RevokeAsync(Channel, Target, name, Owner);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("NOT_FOUND");
        bus.Published.OfType<PermitRevokedEvent>().Should().BeEmpty();
        (await sut.ListActiveGrantsAsync(Channel)).Value.Should().ContainSingle();
    }

    [Fact]
    public async Task Revoke_of_a_grant_that_already_ran_out_says_not_found()
    {
        (PermitService sut, AuthDbContext db, _, _) = Build();
        SeedOwnedChannel(db);
        await db.SaveChangesAsync();
        await sut.GrantRoleAsync(
            Channel,
            Target,
            ManagementRole.Moderator,
            Owner,
            expiresAt: Now.UtcDateTime.AddMinutes(-1),
            reason: null
        );

        Result result = await sut.RevokeAsync(Channel, Target, actionKeyOrRole: null, Owner);

        result.ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task A_stored_Broadcaster_grant_gives_nothing_but_is_listed_and_can_be_taken_back()
    {
        (PermitService sut, AuthDbContext db, _, RoleResolver resolver) = Build();
        SeedOwnedChannel(db);
        db.PermitGrants.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = Target,
                GrantType = PermitGrantType.Role,
                GrantedRole = ManagementRole.Broadcaster,
                GrantedByUserId = Owner,
            }
        );
        await db.SaveChangesAsync();

        (await resolver.ResolveEffectiveLevelAsync(Target, Channel)).Value.Should().Be(0);
        (await sut.ListActiveGrantsAsync(Channel)).Value.Should().ContainSingle();

        Result result = await sut.RevokeAsync(Channel, Target, "broadcaster", Owner);

        result.IsSuccess.Should().BeTrue();
        (await sut.ListActiveGrantsAsync(Channel)).Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Revoke_with_null_selector_removes_all_active_grants()
    {
        (PermitService sut, AuthDbContext db, _, _) = Build();
        SeedMembership(db, Owner, ManagementRole.Broadcaster);
        SeedAction(db, "economy:config:read", floor: 10, grantable: true);
        await db.SaveChangesAsync();
        await sut.GrantRoleAsync(Channel, Target, ManagementRole.Moderator, Owner, null, null);
        await sut.GrantCapabilityAsync(Channel, Target, "economy:config:read", Owner, null, null);

        await sut.RevokeAsync(Channel, Target, actionKeyOrRole: null, Owner);

        (await sut.ListActiveGrantsAsync(Channel)).Value.Should().BeEmpty();
    }

    [Fact]
    public async Task ExpireDueGrants_revokes_only_past_due_grants()
    {
        (PermitService sut, AuthDbContext db, RecordingEventBus bus, _) = Build();
        SeedMembership(db, Owner, ManagementRole.Broadcaster);
        await db.SaveChangesAsync();
        await sut.GrantRoleAsync(
            Channel,
            Target,
            ManagementRole.Moderator,
            Owner,
            expiresAt: Now.UtcDateTime.AddMinutes(-1), // due
            reason: null
        );
        await sut.GrantRoleAsync(
            Channel,
            Mod,
            ManagementRole.Moderator,
            Owner,
            expiresAt: Now.UtcDateTime.AddHours(1), // not due
            reason: null
        );
        bus.Published.Clear();

        Result<int> swept = await sut.ExpireDueGrantsAsync();

        swept.Value.Should().Be(1);
        bus.Published.OfType<PermitRevokedEvent>().Single().Reason.Should().Be("expired");
        (await sut.ListActiveGrantsAsync(Channel))
            .Value.Should()
            .ContainSingle(g => g.UserId == Mod);
    }
}
