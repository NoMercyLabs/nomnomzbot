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
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Auth;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the effective-level MAX rule (roles-permissions §3.2): the resolved level is the maximum across the
/// three planes — community standing, management role, and an active permit role grant — that revoked /
/// expired permits are excluded, that the breakdown reports the winning source, and that a capability is held
/// either by a direct grant or by meeting the action's effective required level (unknown actions fail closed).
/// </summary>
public sealed class RoleResolverTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000b1");
    private static readonly Guid User = Guid.Parse("0192a000-0000-7000-8000-0000000000b2");
    private static readonly Guid Actor = Guid.Parse("0192a000-0000-7000-8000-0000000000b3");
    private static readonly DateTimeOffset Now = new(2026, 6, 21, 12, 0, 0, TimeSpan.Zero);

    private static (RoleResolver Sut, AuthDbContext Db) Build(int? viewAsCeiling = null)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IViewAsScope viewAs = Substitute.For<IViewAsScope>();
        viewAs.CeilingLevel.Returns(viewAsCeiling);
        RoleResolver sut = new(
            db,
            new FakeTimeProvider(Now),
            Substitute.For<IActAsMembershipOverlay>(),
            viewAs
        );
        return (sut, db);
    }

    private static void SeedOwnedChannel(AuthDbContext db) =>
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = User,
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "owned-ext",
                Name = "owned",
                NameNormalized = "owned",
                Status = AuthEnums.ChannelStatus.Active,
            }
        );

    [Fact]
    public async Task ViewAs_moderator_lowers_the_owner_so_an_owner_only_write_is_refused()
    {
        (RoleResolver sut, AuthDbContext db) = Build(
            viewAsCeiling: HttpViewAsScope.ToCeiling("moderator")
        );
        SeedOwnedChannel(db);
        SeedAction(db, "setup:write", defaultLevel: 40, floor: 40);
        SeedAction(db, "commands:read", defaultLevel: 10, floor: 4);
        await db.SaveChangesAsync();

        Result<int> level = await sut.ResolveEffectiveLevelAsync(User, Channel);
        Result<bool> ownerWrite = await sut.HasCapabilityAsync(User, Channel, "setup:write");
        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        level.Value.Should().Be(10);
        ownerWrite.Value.Should().BeFalse();
        access.Value.HeldActionKeys.Should().Equal("commands:read");
    }

    [Fact]
    public async Task ViewAs_viewer_drops_a_direct_capability_grant_too()
    {
        (RoleResolver sut, AuthDbContext db) = Build(
            viewAsCeiling: HttpViewAsScope.ToCeiling("viewer")
        );
        SeedOwnedChannel(db);
        ActionDefinition action = SeedAction(db, "commands:read", defaultLevel: 10, floor: 4);
        db.PermitGrants.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                GrantType = PermitGrantType.Capability,
                ActionDefinitionId = action.Id,
                GrantedByUserId = Channel,
            }
        );
        await db.SaveChangesAsync();

        Result<bool> held = await sut.HasCapabilityAsync(User, Channel, "commands:read");
        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        held.Value.Should().BeFalse();
        access.Value.EffectiveLevel.Should().Be(PermissionLevelNames.ToName(0));
        access.Value.HeldActionKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task ViewAs_moderator_never_raises_a_viewer()
    {
        (RoleResolver sut, AuthDbContext db) = Build(
            viewAsCeiling: HttpViewAsScope.ToCeiling("moderator")
        );
        SeedStanding(db, CommunityStanding.Vip);
        SeedAction(db, "commands:write", defaultLevel: 10, floor: 10);
        await db.SaveChangesAsync();

        Result<int> level = await sut.ResolveEffectiveLevelAsync(User, Channel);
        Result<bool> write = await sut.HasCapabilityAsync(User, Channel, "commands:write");

        level.Value.Should().Be(4);
        write.Value.Should().BeFalse();
    }

    [Theory]
    [InlineData("broadcaster")]
    [InlineData("editor")]
    [InlineData("")]
    [InlineData(null)]
    public void ViewAs_header_names_no_level_above_moderator(string? value) =>
        HttpViewAsScope.ToCeiling(value).Should().BeNull();

    private static ActionDefinition SeedAction(
        AuthDbContext db,
        string key,
        int defaultLevel,
        int floor,
        DangerTier tier = DangerTier.Low
    )
    {
        ActionDefinition action = new()
        {
            ActionKey = key,
            Plane = AuthPlane.Management,
            DefaultLevel = defaultLevel,
            FloorLevel = floor,
            FloorTier = tier,
            IsGrantableViaPermit = true,
        };
        db.ActionDefinitions.Add(action);
        return action;
    }

    private static void SeedStanding(AuthDbContext db, CommunityStanding standing) =>
        db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                Standing = standing,
                LevelValue = standing.ToLevel(),
                Source = StandingSource.ChatTags,
            }
        );

    private static void SeedModerator(AuthDbContext db) =>
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                ManagementRole = ManagementRole.Moderator,
                LevelValue = ManagementRole.Moderator.ToLevel(),
                Source = MembershipSource.TwitchBadge,
                GrantedAt = Now.UtcDateTime,
            }
        );

    [Fact]
    public async Task ResolveEffectiveLevel_takes_the_MAX_across_all_three_planes()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                Standing = CommunityStanding.Vip,
                LevelValue = CommunityStanding.Vip.ToLevel(),
                Source = StandingSource.ChatTags,
            }
        );
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                ManagementRole = ManagementRole.Moderator,
                LevelValue = ManagementRole.Moderator.ToLevel(),
                Source = MembershipSource.TwitchBadge,
                GrantedAt = Now.UtcDateTime,
            }
        );
        db.PermitGrants.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                GrantType = PermitGrantType.Role,
                GrantedRole = ManagementRole.Editor,
                GrantedByUserId = Channel,
            }
        );
        await db.SaveChangesAsync();

        Result<int> level = await sut.ResolveEffectiveLevelAsync(User, Channel);

        // MAX(Vip 4, Moderator 10, permit Editor 30) = 30.
        level.IsSuccess.Should().BeTrue();
        level.Value.Should().Be(30);
    }

    [Fact]
    public async Task ResolveEffectiveLevel_with_no_records_is_Everyone_zero()
    {
        (RoleResolver sut, _) = Build();

        Result<int> level = await sut.ResolveEffectiveLevelAsync(User, Channel);

        level.Value.Should().Be(0);
    }

    [Fact]
    public async Task ResolveEffectiveLevel_for_the_channel_owner_is_Broadcaster()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        // Ownership alone — no standing/membership/permit rows — must resolve to Broadcaster (40), so a fresh
        // self-host streamer can use their own channel's dashboard (action floor: dashboard:read = 10).
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = User,
                TwitchChannelId = "12345",
                Name = "stoney",
                NameNormalized = "stoney",
            }
        );
        await db.SaveChangesAsync();

        Result<int> level = await sut.ResolveEffectiveLevelAsync(User, Channel);

        level.IsSuccess.Should().BeTrue();
        level.Value.Should().Be(40);
    }

    [Fact]
    public async Task ResolveEffectiveLevel_for_a_non_owner_with_no_grants_is_zero()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        // Channel owned by someone else and the caller has no grants → not the owner → stays Everyone (0).
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = Guid.Parse("0192a000-0000-7000-8000-0000000000c9"),
                TwitchChannelId = "67890",
                Name = "other",
                NameNormalized = "other",
            }
        );
        await db.SaveChangesAsync();

        Result<int> level = await sut.ResolveEffectiveLevelAsync(User, Channel);

        level.Value.Should().Be(0);
    }

    [Fact]
    public async Task ResolveEffectiveLevel_excludes_expired_and_revoked_permits()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        db.PermitGrants.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                GrantType = PermitGrantType.Role,
                GrantedRole = ManagementRole.Broadcaster,
                GrantedByUserId = Channel,
                ExpiresAt = Now.UtcDateTime.AddHours(-1), // expired
            }
        );
        db.PermitGrants.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                GrantType = PermitGrantType.Role,
                GrantedRole = ManagementRole.Editor,
                GrantedByUserId = Channel,
                RevokedAt = Now.UtcDateTime, // revoked
            }
        );
        await db.SaveChangesAsync();

        Result<int> level = await sut.ResolveEffectiveLevelAsync(User, Channel);

        // Both permits are inactive → no contribution → Everyone(0).
        level.Value.Should().Be(0);
    }

    [Fact]
    public async Task ResolveAccess_reports_the_winning_source()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                ManagementRole = ManagementRole.Moderator,
                LevelValue = ManagementRole.Moderator.ToLevel(),
                Source = MembershipSource.TwitchBadge,
                GrantedAt = Now.UtcDateTime,
            }
        );
        db.PermitGrants.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                GrantType = PermitGrantType.Role,
                GrantedRole = ManagementRole.Editor,
                GrantedByUserId = Channel,
            }
        );
        await db.SaveChangesAsync();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        access.Value.EffectiveLevel.Should().Be(nameof(PermissionLevel.Editor));
        access.Value.WinningSource.Should().Be("permit");
        access.Value.ManagementLevel.Should().Be(nameof(PermissionLevel.Moderator));
        access.Value.PermitRole.Should().Be(nameof(ManagementRole.Editor));
    }

    [Fact]
    public async Task HasCapability_is_true_when_resolved_level_meets_the_action_floor()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        db.ActionDefinitions.Add(
            new()
            {
                ActionKey = "economy:config:read",
                Plane = AuthPlane.Management,
                DefaultLevel = 10,
                FloorLevel = 10,
                FloorTier = DangerTier.Low,
                IsGrantableViaPermit = true,
            }
        );
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                ManagementRole = ManagementRole.Moderator,
                LevelValue = ManagementRole.Moderator.ToLevel(),
                Source = MembershipSource.TwitchBadge,
                GrantedAt = Now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        (await sut.HasCapabilityAsync(User, Channel, "economy:config:read"))
            .Value.Should()
            .BeTrue();
        (await sut.HasCapabilityAsync(User, Channel, "unknown:action")).Value.Should().BeFalse();
    }

    [Fact]
    public async Task HasCapability_is_true_via_a_direct_capability_grant_below_the_floor()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        ActionDefinition action = new()
        {
            ActionKey = "code:script:author",
            Plane = AuthPlane.Management,
            DefaultLevel = 40,
            FloorLevel = 40,
            FloorTier = DangerTier.Critical,
            IsGrantableViaPermit = true,
        };
        db.ActionDefinitions.Add(action);
        // The caller is only a Moderator (10) — far below the Critical floor (40) — but holds a direct grant.
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                ManagementRole = ManagementRole.Moderator,
                LevelValue = ManagementRole.Moderator.ToLevel(),
                Source = MembershipSource.TwitchBadge,
                GrantedAt = Now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();
        db.PermitGrants.Add(
            new()
            {
                BroadcasterId = Channel,
                UserId = User,
                GrantType = PermitGrantType.Capability,
                ActionDefinitionId = action.Id,
                GrantedByUserId = Channel,
            }
        );
        await db.SaveChangesAsync();

        (await sut.HasCapabilityAsync(User, Channel, "code:script:author")).Value.Should().BeTrue();
    }

    [Fact]
    public async Task ResolveAccess_HeldActionKeys_excludes_a_Moderator_default_action_for_a_bare_Vip()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        // commands:read defaults to Moderator (10) with a Vip(4) floor; moderation:ban is Moderator-floored (10).
        SeedAction(db, "commands:read", defaultLevel: 10, floor: 4);
        SeedAction(db, "moderation:ban", defaultLevel: 10, floor: 10);
        SeedStanding(db, CommunityStanding.Vip);
        await db.SaveChangesAsync();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        // A bare VIP (level 4) clears neither: both default to Moderator (10) with no override lowering them.
        access.IsSuccess.Should().BeTrue();
        access
            .Value.EffectiveLevel.Should()
            .Be(PermissionLevelNames.ToName(CommunityStanding.Vip.ToLevel()));
        access.Value.HeldActionKeys.Should().NotContain("commands:read");
        access.Value.HeldActionKeys.Should().NotContain("moderation:ban");
    }

    [Fact]
    public async Task ResolveAccess_HeldActionKeys_folds_in_a_broadcaster_override_lowering_commands_read_to_Vip()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        FakeTimeProvider clock = new(Now);
        RoleResolver sut = new(
            db,
            clock,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        ActionAuthorizationService overrides = new(db, sut, new RecordingEventBus(), clock);
        SeedAction(db, "commands:read", defaultLevel: 10, floor: 4);
        SeedAction(db, "moderation:ban", defaultLevel: 10, floor: 10);
        SeedStanding(db, CommunityStanding.Vip);
        await db.SaveChangesAsync();

        // The broadcaster lowers commands:read to Vip via a ChannelActionOverride.
        Result<int> stored = await overrides.SetActionOverrideAsync(
            Channel,
            "commands:read",
            CommunityStanding.Vip.ToLevel(),
            Actor
        );
        stored.IsSuccess.Should().BeTrue();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        // The same VIP now CLEARS commands:read (override folded in) but still not the Moderator-floored ban —
        // an override can never drop a Moderator-floored destructive action onto a VIP.
        access.Value.HeldActionKeys.Should().Contain("commands:read");
        access.Value.HeldActionKeys.Should().NotContain("moderation:ban");
    }

    [Fact]
    public async Task ResolveAccess_HeldActionKeys_for_a_Moderator_holds_every_Moderator_floored_key()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        SeedAction(db, "commands:read", defaultLevel: 10, floor: 4);
        SeedAction(db, "moderation:ban", defaultLevel: 10, floor: 10);
        SeedAction(db, "moderation:read", defaultLevel: 10, floor: 10);
        // A Broadcaster/Critical action the Moderator must NOT clear.
        SeedAction(db, "roles:manage", defaultLevel: 40, floor: 40, tier: DangerTier.Critical);
        SeedModerator(db);
        await db.SaveChangesAsync();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        access
            .Value.EffectiveLevel.Should()
            .Be(PermissionLevelNames.ToName(ManagementRole.Moderator.ToLevel()));
        access
            .Value.HeldActionKeys.Should()
            .Contain(["commands:read", "moderation:ban", "moderation:read"]);
        access.Value.HeldActionKeys.Should().NotContain("roles:manage");
    }

    // Stoney, 2026-11-18: "anything that requires broadcaster permissions should also not be displayed in the
    // ui for me as a moderator." In a channel that did not onboard, a moderator holds only what their own
    // Twitch access can do; the server refuses the rest too.
    [Theory]
    [InlineData(false, new[] { "chat:read", "moderation:ban" })]
    [InlineData(
        true,
        new[] { "channel:title:write", "chat:read", "commands:read", "moderation:ban" }
    )]
    public async Task A_moderator_holds_only_the_moderator_view_in_a_channel_that_did_not_onboard(
        bool onboarded,
        string[] expectedHeld
    )
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        SeedChannelOwnedBy(db, Actor, onboarded);
        SeedAction(db, "commands:read", defaultLevel: 10, floor: 4);
        SeedAction(db, "channel:title:write", defaultLevel: 10, floor: 10);
        SeedAction(db, "chat:read", defaultLevel: 10, floor: 4);
        SeedAction(db, "moderation:ban", defaultLevel: 10, floor: 10);
        SeedModerator(db);
        await db.SaveChangesAsync();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);
        Result<bool> commands = await sut.HasCapabilityAsync(User, Channel, "commands:read");
        Result<bool> ban = await sut.HasCapabilityAsync(User, Channel, "moderation:ban");

        access.Value.HeldActionKeys.Should().Equal(expectedHeld);
        commands.Value.Should().Be(onboarded);
        ban.Value.Should().BeTrue();
    }

    // The economy runs on the bot, so in a channel that did not onboard no one holds it, on either plane.
    [Theory]
    [InlineData(AuthPlane.Community, "economy:catalog:read", false)]
    [InlineData(AuthPlane.Community, "economy:games:play", false)]
    [InlineData(AuthPlane.Management, "economy:config:read", false)]
    [InlineData(AuthPlane.Community, "chat:send-command", true)]
    [InlineData(AuthPlane.Management, "moderation:ban", true)]
    [InlineData(AuthPlane.Management, "moderation:chatcolor:write", false)]
    public void The_moderator_view_drops_the_economy_in_a_channel_that_did_not_onboard(
        AuthPlane plane,
        string actionKey,
        bool allowed
    ) => ModeratorViewActions.Allows(plane, actionKey).Should().Be(allowed);

    // Owner, 2026-11-06: a moderator holds everything their own Twitch access allows, before onboarding.
    // Twitch gives every moderator these five powers, while the seed holds them at LeadModerator. The
    // suspicious mark has a read key and a write key.
    private const int LeadModeratorLevel = 20;

    private static readonly string[] TwitchModeratorPowers =
    [
        "moderation:automod:twitch:manage",
        "moderation:blocklist:write",
        "moderation:shieldmode:write",
        "moderation:suspicioususer:read",
        "moderation:suspicioususer:write",
        "moderation:unbanrequest:resolve",
    ];

    private static void SeedPowerActions(AuthDbContext db)
    {
        foreach (string key in TwitchModeratorPowers)
            SeedAction(db, key, defaultLevel: LeadModeratorLevel, floor: LeadModeratorLevel);
        SeedAction(db, "moderation:vip", defaultLevel: 40, floor: 40);
        SeedAction(db, "moderation:moderator:write", defaultLevel: 40, floor: 40);
    }

    [Fact]
    public async Task A_moderator_of_a_channel_that_did_not_onboard_holds_the_five_Twitch_moderator_powers()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        SeedChannelOwnedBy(db, Actor, onboarded: false);
        SeedPowerActions(db);
        SeedModerator(db);
        await db.SaveChangesAsync();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        access.Value.HeldActionKeys.Should().Equal(TwitchModeratorPowers);
        foreach (string key in TwitchModeratorPowers)
            (await sut.HasCapabilityAsync(User, Channel, key)).Value.Should().BeTrue(key);
        (await sut.HasCapabilityAsync(User, Channel, "moderation:vip")).Value.Should().BeFalse();
        (await sut.HasCapabilityAsync(User, Channel, "moderation:moderator:write"))
            .Value.Should()
            .BeFalse();
    }

    [Fact]
    public async Task A_moderator_of_an_onboarded_channel_still_needs_LeadModerator_for_the_five_powers()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        SeedChannelOwnedBy(db, Actor, onboarded: true);
        SeedPowerActions(db);
        SeedModerator(db);
        await db.SaveChangesAsync();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        access.Value.HeldActionKeys.Should().BeEmpty();
        foreach (string key in TwitchModeratorPowers)
            (await sut.HasCapabilityAsync(User, Channel, key)).Value.Should().BeFalse(key);
    }

    [Fact]
    public async Task A_plain_viewer_of_a_channel_that_did_not_onboard_holds_none_of_the_five_powers()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        SeedChannelOwnedBy(db, Actor, onboarded: false);
        SeedPowerActions(db);
        await db.SaveChangesAsync();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        access.Value.HeldActionKeys.Should().BeEmpty();
        foreach (string key in TwitchModeratorPowers)
            (await sut.HasCapabilityAsync(User, Channel, key)).Value.Should().BeFalse(key);
    }

    [Fact]
    public async Task The_owner_keeps_every_key_on_their_own_channel_before_it_onboards()
    {
        (RoleResolver sut, AuthDbContext db) = Build();
        SeedChannelOwnedBy(db, User, onboarded: false);
        SeedAction(db, "commands:read", defaultLevel: 10, floor: 4);
        SeedAction(db, "moderation:ban", defaultLevel: 10, floor: 10);
        await db.SaveChangesAsync();

        Result<ResolvedAccessDto> access = await sut.ResolveAccessAsync(User, Channel);

        access.Value.HeldActionKeys.Should().Equal("commands:read", "moderation:ban");
    }

    private static void SeedChannelOwnedBy(AuthDbContext db, Guid ownerUserId, bool onboarded) =>
        db.Channels.Add(
            new()
            {
                Id = Channel,
                OwnerUserId = ownerUserId,
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "modded-ext",
                Name = "modded",
                NameNormalized = "modded",
                Status = AuthEnums.ChannelStatus.Active,
                IsOnboarded = onboarded,
            }
        );
}
