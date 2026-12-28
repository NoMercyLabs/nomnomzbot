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

using System.Security.Claims;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Auth;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the Plane-C tenant operations (stream-admin.md §3.2): suspend/reinstate really flip the tenant's
/// lifecycle columns and emit <c>TenantSuspensionChangedEvent</c>; every op funnels through
/// <c>AuthorizePlatformAsync</c> (audited on SaaS, FORBIDDEN + denied-audit without the key); support access
/// is a time-boxed, tenant-narrowed <c>platform-support</c> assignment the caller can end; and the audit
/// search filters the append-only log.
/// </summary>
public sealed class PlatformAdminServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 7, 17, 3, 0, 0, TimeSpan.Zero);
    private static readonly PaginationParams Page = new();

    private static (
        PlatformAdminService Sut,
        AuthDbContext Db,
        RecordingEventBus Bus,
        ISessionRevocationService Revocation,
        IDatabaseMigrator Migrator
    ) Build(DeploymentMode mode = DeploymentMode.Saas)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        RecordingEventBus bus = new();
        FakeTimeProvider clock = new(Now);
        ISessionRevocationService revocation = Substitute.For<ISessionRevocationService>();
        // These tests are about the admin gate; what a delete ends is proved by DeletedChannelAccessTests and
        // DeletedChannelPlanTests.
        IDeletedChannelPlanService plans = Substitute.For<IDeletedChannelPlanService>();
        ChannelService channelService = new(
            db,
            clock,
            bus,
            Substitute.For<IChannelRegistry>(),
            Substitute.For<Application.Contracts.Twitch.ITwitchEventSubService>(),
            Substitute.For<Domain.Chat.Interfaces.IChatProvider>(),
            Substitute.For<Application.Commands.Builtin.IBuiltinResponseComposer>(),
            Substitute.For<Application.Identity.Services.IBotModeratorStatusService>(),
            Substitute.For<Application.Platform.Services.ISupportContactService>(),
            Substitute.For<Application.Integrations.Services.IDeletedChannelAccessService>(),
            plans,
            new(mode)
        );
        // AuthDbContext maps a focused subset of the full model (S004d), so this harness never exercises
        // ChannelDeletePreviewService's real counting pass (proved exhaustively elsewhere, against its own
        // full-model harness, by ChannelDeleteBlastRadiusTests + ChannelBlastRadiusSourcesCompletenessTests)
        // — only the admin-gate wrapping around it.
        ChannelDeletePreviewService deletePreview = new(db, clock, plans);
        IDatabaseMigrator migrator = Substitute.For<IDatabaseMigrator>();
        PlatformAdminService sut = new(
            db,
            new PlatformIamService(db, bus, clock, new(mode)),
            Jwt(),
            bus,
            clock,
            revocation,
            deletePreview,
            channelService,
            migrator,
            new TenantMemberDirectoryService(db)
        );
        return (sut, db, bus, revocation, migrator);
    }

    /// <summary>
    /// Seeds an OPEN, time-boxed support-access grant for <paramref name="principal"/> — the session an
    /// impersonation mint is required to ride on (S089a) — scoped to a fresh tenant that
    /// <paramref name="member"/> is a viewer of, so the grant covers acting as that user.
    /// </summary>
    private static Guid SeedOpenGrant(
        AuthDbContext db,
        Guid principal,
        DateTime expiresAt,
        Guid member
    )
    {
        Guid scopeChannel = SeedTenant(db, $"scope_{Guid.NewGuid():N}");
        db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = scopeChannel,
                UserId = member,
                Standing = CommunityStanding.Everyone,
            }
        );
        return db
            .IamRoleAssignments.Add(
                new()
                {
                    PrincipalId = principal,
                    AssignedByPrincipalId = principal,
                    ScopeChannelId = scopeChannel,
                    ExpiresAt = expiresAt,
                    Reason = "support session",
                }
            )
            .Entity.Id;
    }

    /// <summary>
    /// A real HS256 token service on the system clock (so a minted token is valid "now" for
    /// <c>ValidateAccessTokenAsync</c>). A second instance from this same fixed config verifies tokens the service
    /// under test minted — identical secret/issuer/audience is all validation needs.
    /// </summary>
    internal static JwtTokenService Jwt() =>
        new(
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        { "Jwt:Secret", "super-secret-key-that-is-at-least-32-bytes-long!" },
                        { "Jwt:Issuer", "TestIssuer" },
                        { "Jwt:Audience", "TestAudience" },
                        { "Jwt:ExpiryMinutes", "60" },
                    }
                )
                .Build(),
            TimeProvider.System
        );

    /// <summary>An operator IAM principal bound to <paramref name="userId"/>, holding <paramref name="keys"/> via one role (SaaS on).</summary>
    private static Guid SeedPrincipalFor(
        AuthDbContext db,
        Guid userId,
        string name,
        params string[] keys
    )
    {
        Guid principalId = Guid.NewGuid();
        Guid roleId = Guid.NewGuid();
        db.IamPrincipals.Add(
            new()
            {
                Id = principalId,
                PrincipalType = IamPrincipalType.Employee,
                UserId = userId,
                Name = name,
                IsActive = true,
            }
        );
        db.IamRoles.Add(new() { Id = roleId, Name = $"role-{roleId}" });
        foreach (string key in keys)
        {
            Guid permissionId = Guid.NewGuid();
            db.IamPermissions.Add(
                new()
                {
                    Id = permissionId,
                    Key = key,
                    Category = IamCategory.Iam,
                }
            );
            db.IamRolePermissions.Add(new() { RoleId = roleId, PermissionId = permissionId });
        }
        db.IamRoleAssignments.Add(
            new()
            {
                PrincipalId = principalId,
                RoleId = roleId,
                AssignedByPrincipalId = principalId,
            }
        );
        return principalId;
    }

    private static Guid SeedUser(AuthDbContext db, string name, bool isPlatformPrincipal)
    {
        Guid userId = Guid.NewGuid();
        db.Users.Add(
            new()
            {
                Id = userId,
                Username = name,
                UsernameNormalized = name,
                DisplayName = name,
                IsPlatformPrincipal = isPlatformPrincipal,
            }
        );
        return userId;
    }

    /// <summary>An IAM principal holding <paramref name="permissionKeys"/> via one role — SaaS mode on.</summary>
    private static Guid SeedPrincipal(AuthDbContext db, params string[] permissionKeys)
    {
        Guid principalId = Guid.NewGuid();
        Guid roleId = Guid.NewGuid();
        db.IamPrincipals.Add(
            new()
            {
                Id = principalId,
                PrincipalType = IamPrincipalType.Employee,
                Name = "operator",
                IsActive = true,
            }
        );
        db.IamRoles.Add(new() { Id = roleId, Name = $"role-{roleId}" });
        foreach (string key in permissionKeys)
        {
            Guid permissionId = Guid.NewGuid();
            db.IamPermissions.Add(
                new()
                {
                    Id = permissionId,
                    Key = key,
                    Category = IamCategory.Iam,
                }
            );
            db.IamRolePermissions.Add(new() { RoleId = roleId, PermissionId = permissionId });
        }
        db.IamRoleAssignments.Add(
            new()
            {
                PrincipalId = principalId,
                RoleId = roleId,
                AssignedByPrincipalId = principalId,
            }
        );
        return principalId;
    }

    private static Guid SeedTenant(AuthDbContext db, string name = "stoney_eagle")
    {
        Guid ownerId = Guid.NewGuid();
        Guid channelId = Guid.NewGuid();
        db.Users.Add(
            new()
            {
                Id = ownerId,
                Username = name,
                UsernameNormalized = name,
                DisplayName = name,
            }
        );
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = ownerId,
                TwitchChannelId = $"tw-{name}",
                Name = name,
                NameNormalized = name,
            }
        );
        return channelId;
    }

    [Fact]
    public async Task Suspend_flips_the_lifecycle_columns_audits_and_publishes()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:suspend");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        Result result = await sut.SuspendTenantAsync(
            principal,
            tenant,
            new("suspended", "ToS violation")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        Channel channel = await db.Channels.SingleAsync(c => c.Id == tenant);
        channel.Status.Should().Be(AuthEnums.ChannelStatus.Suspended);
        channel.SuspendedAt.Should().Be(Now.UtcDateTime);
        channel.SuspendedReason.Should().Be("ToS violation");

        // The authorize call wrote the tenant-targeted audit row (SaaS mode — principals exist).
        IamAuditLog audit = await db.IamAuditLogs.SingleAsync(a =>
            a.Permission == "tenant:suspend"
        );
        audit.TargetBroadcasterId.Should().Be(tenant);
        audit.Justification.Should().Be("ToS violation");
        audit.Outcome.Should().Be(IamOutcome.Allowed);

        TenantSuspensionChangedEvent published = bus
            .Published.OfType<TenantSuspensionChangedEvent>()
            .Single();
        published.TargetBroadcasterId.Should().Be(tenant);
        published.NewStatus.Should().Be("suspended");
    }

    [Fact]
    public async Task Suspend_rejects_an_invalid_status_and_requires_the_permission()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid unpermitted = SeedPrincipal(db, "tenant:read"); // holds a key, but not tenant:suspend
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        (await sut.SuspendTenantAsync(unpermitted, tenant, new("active", "nope")))
            .ErrorCode.Should()
            .Be("VALIDATION_FAILED");

        Result denied = await sut.SuspendTenantAsync(unpermitted, tenant, new("suspended", "nope"));
        denied.ErrorCode.Should().Be("FORBIDDEN");
        (await db.Channels.SingleAsync(c => c.Id == tenant)).Status.Should().Be("active");
        // The denial itself was audited.
        (await db.IamAuditLogs.SingleAsync(a => a.Permission == "tenant:suspend"))
            .Outcome.Should()
            .Be(IamOutcome.Denied);
    }

    [Fact]
    public async Task Suspend_refuses_the_operators_own_channel_and_leaves_it_untouched()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();
        Guid owner = (await db.Channels.SingleAsync(c => c.Id == tenant)).OwnerUserId;
        Guid self = SeedPrincipalFor(db, owner, "self", "tenant:suspend");
        await db.SaveChangesAsync();

        Result result = await sut.SuspendTenantAsync(self, tenant, new("suspended", "oops"));

        result.ErrorCode.Should().Be("SELF_SUSPEND");
        Channel channel = await db.Channels.SingleAsync(c => c.Id == tenant);
        channel.Status.Should().Be(AuthEnums.ChannelStatus.Active);
        channel.SuspendedAt.Should().BeNull();
        bus.Published.OfType<TenantSuspensionChangedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Reinstate_restores_active_and_clears_the_suspension_fields()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:suspend");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();
        await sut.SuspendTenantAsync(principal, tenant, new("platform_banned", "spam"));

        Result result = await sut.ReinstateTenantAsync(principal, tenant, "appeal accepted");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        Channel channel = await db.Channels.SingleAsync(c => c.Id == tenant);
        channel.Status.Should().Be(AuthEnums.ChannelStatus.Active);
        channel.SuspendedAt.Should().BeNull();
        channel.SuspendedReason.Should().BeNull();
        bus.Published.OfType<TenantSuspensionChangedEvent>().Last().NewStatus.Should().Be("active");
    }

    [Fact]
    public async Task Suspend_and_reinstate_reach_every_channel_of_the_owner_and_nobody_else()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:suspend");
        Guid twitch = SeedTenant(db);
        Guid stranger = SeedTenant(db, "someone_else");
        await db.SaveChangesAsync();
        Guid owner = (await db.Channels.SingleAsync(c => c.Id == twitch)).OwnerUserId;
        List<Guid> owned = [twitch];
        foreach (string platform in new[] { AuthEnums.Platform.YouTube, AuthEnums.Platform.Kick })
        {
            Channel channel = new()
            {
                OwnerUserId = owner,
                Provider = platform,
                ExternalChannelId = $"{platform}-1",
                Name = "streamer",
                NameNormalized = "streamer",
            };
            db.Channels.Add(channel);
            owned.Add(channel.Id);
        }
        await db.SaveChangesAsync();

        // Named by its Kick channel: any channel of the owner stands for all of them.
        Result suspended = await sut.SuspendTenantAsync(
            principal,
            owned[2],
            new("suspended", "spam")
        );

        suspended.IsSuccess.Should().BeTrue(suspended.ErrorMessage);
        List<Guid> suspendedIds = await db
            .Channels.Where(c => c.Status == AuthEnums.ChannelStatus.Suspended)
            .Select(c => c.Id)
            .ToListAsync();
        suspendedIds.Should().BeEquivalentTo(owned).And.NotContain(stranger);
        bus.Published.OfType<ChannelSuspendedEvent>()
            .Select(raised => raised.BroadcasterId)
            .Should()
            .BeEquivalentTo(owned);

        Result reinstated = await sut.ReinstateTenantAsync(principal, twitch, "appeal accepted");

        reinstated.IsSuccess.Should().BeTrue(reinstated.ErrorMessage);
        (await db.Channels.CountAsync(c => c.Status == AuthEnums.ChannelStatus.Suspended))
            .Should()
            .Be(0);
        bus.Published.OfType<ChannelReinstatedEvent>()
            .Select(raised => raised.BroadcasterId)
            .Should()
            .BeEquivalentTo(owned);
    }

    [Fact]
    public async Task Suspend_raises_the_channel_scoped_ChannelSuspended_for_the_acting_operator()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid operatorUser = Guid.NewGuid();
        Guid principal = SeedPrincipalFor(db, operatorUser, "ops", "tenant:suspend");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        Result result = await sut.SuspendTenantAsync(
            principal,
            tenant,
            new("platform_banned", "ToS violation")
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        ChannelSuspendedEvent raised = bus.Published.OfType<ChannelSuspendedEvent>().Single();
        raised.BroadcasterId.Should().Be(tenant, "a channel script triggers on its own channel");
        raised.Status.Should().Be("platform_banned");
        raised.Reason.Should().Be("ToS violation");
        raised.ActorUserId.Should().Be(operatorUser);
    }

    [Fact]
    public async Task A_refused_suspend_raises_no_ChannelSuspended()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid unpermitted = SeedPrincipal(db, "tenant:other");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        (await sut.SuspendTenantAsync(unpermitted, tenant, new("suspended", "nope")))
            .IsFailure.Should()
            .BeTrue();

        bus.Published.OfType<ChannelSuspendedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Reinstate_raises_the_channel_scoped_ChannelReinstated_for_the_acting_operator()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid operatorUser = Guid.NewGuid();
        Guid principal = SeedPrincipalFor(db, operatorUser, "ops", "tenant:suspend");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();
        await sut.SuspendTenantAsync(principal, tenant, new("suspended", "spam"));

        Result result = await sut.ReinstateTenantAsync(principal, tenant, "appeal accepted");

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        ChannelReinstatedEvent raised = bus.Published.OfType<ChannelReinstatedEvent>().Single();
        raised.BroadcasterId.Should().Be(tenant);
        raised.ActorUserId.Should().Be(operatorUser);
    }

    [Fact]
    public async Task BeginTenantAccess_creates_a_scoped_timeboxed_support_assignment()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:access");
        Guid tenant = SeedTenant(db);
        db.IamRoles.Add(new() { Id = Guid.NewGuid(), Name = "platform-support" });
        await db.SaveChangesAsync();
        DateTime expires = Now.UtcDateTime.AddHours(4);

        Result<TenantAccessGrantDto> result = await sut.BeginTenantAccessAsync(
            principal,
            tenant,
            new("support ticket 99", BreakGlass: false, expires)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.TargetBroadcasterId.Should().Be(tenant);
        result.Value.ExpiresAt.Should().Be(expires);

        // The grant IS a role assignment: platform-support, narrowed to the tenant, time-boxed.
        IamRoleAssignment assignment = await db.IamRoleAssignments.SingleAsync(a =>
            a.Id == result.Value.Id
        );
        assignment.PrincipalId.Should().Be(principal);
        assignment.ScopeChannelId.Should().Be(tenant);
        assignment.ExpiresAt.Should().Be(expires);
        assignment.Reason.Should().Be("support ticket 99");

        bus.Published.OfType<TenantAccessGrantedEvent>()
            .Single()
            .AccessGrantId.Should()
            .Be(result.Value.Id);
    }

    /// <summary>
    /// Reproduces the "act as owner" 500: the dashboard's begin-access call omits <c>ExpiresAt</c>
    /// (BeginTenantAccessBody has no field for it). Before the fix this persisted a NULL-expiry grant, which
    /// StartImpersonationAsync's `ExpiresAt != null &amp;&amp; ExpiresAt > now` check always failed to match —
    /// so the very next impersonate call was refused with SESSION_REQUIRED (which BaseController then had no
    /// mapping for, surfacing as a bare 500). The grant must resolve to a real, non-null, still-future expiry
    /// on its own.
    /// </summary>
    [Fact]
    public async Task BeginTenantAccess_defaults_a_bounded_future_expiry_when_the_request_omits_one()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:access");
        Guid tenant = SeedTenant(db);
        db.IamRoles.Add(new() { Id = Guid.NewGuid(), Name = "platform-support" });
        await db.SaveChangesAsync();

        Result<TenantAccessGrantDto> result = await sut.BeginTenantAccessAsync(
            principal,
            tenant,
            new("support ticket, no explicit expiry", BreakGlass: false, ExpiresAt: null)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.ExpiresAt.Should().NotBeNull();
        result.Value.ExpiresAt!.Value.Should().BeAfter(Now.UtcDateTime);
        // Bounded, not permanent — a "temporary support access" grant must actually expire.
        result.Value.ExpiresAt!.Value.Should().BeOnOrBefore(Now.UtcDateTime.AddHours(24));

        IamRoleAssignment assignment = await db.IamRoleAssignments.SingleAsync(a =>
            a.Id == result.Value.Id
        );
        assignment.ExpiresAt.Should().Be(result.Value.ExpiresAt);
    }

    /// <summary>
    /// The full "act as owner" path exactly as the dashboard drives it: begin access with NO explicit
    /// expiry, then immediately mint an impersonation token off the returned grant id. Both steps must
    /// succeed, and the minted token's tenant claim must resolve to the IMPERSONATED owner's own channel —
    /// not the operator's — while the real operator rides only the non-authoritative `act` claim.
    /// </summary>
    [Fact]
    public async Task ActAsOwner_full_path_begin_access_then_impersonate_resolves_the_target_tenant()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid operatorUserId = SeedUser(db, "operator", isPlatformPrincipal: true);
        Guid principal = SeedPrincipalFor(
            db,
            operatorUserId,
            "operator",
            "tenant:access",
            "user:impersonate"
        );
        Guid ownerUserId = SeedUser(db, "tenant_owner", isPlatformPrincipal: false);
        Guid tenant = Guid.NewGuid();
        db.Channels.Add(
            new()
            {
                Id = tenant,
                OwnerUserId = ownerUserId,
                TwitchChannelId = "tw-owned-chan",
                Name = "owned_chan",
                NameNormalized = "owned_chan",
            }
        );
        db.IamRoles.Add(new() { Id = Guid.NewGuid(), Name = "platform-support" });
        await db.SaveChangesAsync();

        Result<TenantAccessGrantDto> grant = await sut.BeginTenantAccessAsync(
            principal,
            tenant,
            new("act as owner for a support ticket", BreakGlass: false, ExpiresAt: null)
        );
        grant.IsSuccess.Should().BeTrue(grant.ErrorMessage);

        Result<ImpersonationTokenDto> result = await sut.StartImpersonationAsync(
            principal,
            ownerUserId,
            grant.Value.Id,
            "act as owner for a support ticket"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.User.Id.Should().Be(ownerUserId.ToString());

        // Read raw, not via ValidateAccessTokenAsync: the default grant expiry (and its clamp on the token's own
        // `exp`) is computed off the fixture's FAKE clock (Now), which validation would compare against the
        // REAL system clock — exactly like the sibling tests above, so this reads claims without re-deriving
        // that mismatch.
        JsonWebToken raw = new JsonWebTokenHandler().ReadJsonWebToken(result.Value.AccessToken);
        // The dashboard resolves tenant context from this claim — it must be the OWNER's channel.
        raw.Claims.Should()
            .ContainSingle(c => c.Type == JwtTokenService.TenantClaim)
            .Which.Value.Should()
            .Be(tenant.ToString());
        raw.Claims.Should()
            .ContainSingle(c => c.Type == ClaimTypes.NameIdentifier)
            .Which.Value.Should()
            .Be(ownerUserId.ToString());

        raw.Claims.Should()
            .ContainSingle(c => c.Type == JwtTokenService.ActorClaim)
            .Which.Value.Should()
            .Be(operatorUserId.ToString());
    }

    /// <summary>
    /// Every act-as attempt begins a support session. A session left open by an attempt that never reached Exit
    /// (a reload drops act-as from memory) must not stack beside the new one: beginning access to a tenant ends
    /// the operator's own still-open support session on that SAME tenant and revokes its <c>sid</c>, so an
    /// orphaned act-as token dies with it. Other tenants, other operators and non-support assignments stay open.
    /// </summary>
    [Fact]
    public async Task BeginTenantAccess_supersedes_the_operators_still_open_support_session_on_the_same_tenant()
    {
        (PlatformAdminService sut, AuthDbContext db, _, ISessionRevocationService revocation, _) =
            Build();
        Guid principal = SeedPrincipal(db, "tenant:access");
        Guid otherOperator = SeedPrincipal(db, "tenant:access");
        Guid tenant = SeedTenant(db);
        Guid otherTenant = SeedTenant(db, "other_channel");
        Guid supportRoleId = Guid.NewGuid();
        db.IamRoles.Add(new() { Id = supportRoleId, Name = "platform-support" });
        Guid staffRoleId = Guid.NewGuid();
        db.IamRoles.Add(new() { Id = staffRoleId, Name = "tenant-staff" });
        Guid staffAssignment = db
            .IamRoleAssignments.Add(
                new()
                {
                    PrincipalId = principal,
                    RoleId = staffRoleId,
                    ScopeChannelId = tenant,
                    AssignedByPrincipalId = principal,
                    Reason = "standing tenant staffing",
                }
            )
            .Entity.Id;
        await db.SaveChangesAsync();

        Guid orphaned = (
            await sut.BeginTenantAccessAsync(principal, tenant, new("first attempt", false, null))
        )
            .Value
            .Id;
        Guid onOtherTenant = (
            await sut.BeginTenantAccessAsync(principal, otherTenant, new("elsewhere", false, null))
        )
            .Value
            .Id;
        Guid otherOperatorsSession = (
            await sut.BeginTenantAccessAsync(otherOperator, tenant, new("colleague", false, null))
        )
            .Value
            .Id;

        Result<TenantAccessGrantDto> retried = await sut.BeginTenantAccessAsync(
            principal,
            tenant,
            new("second attempt", false, null)
        );

        retried.IsSuccess.Should().BeTrue(retried.ErrorMessage);
        retried.Value.Id.Should().NotBe(orphaned);

        List<IamRoleAssignment> rows = await db.IamRoleAssignments.ToListAsync();
        rows.Single(a => a.Id == orphaned).RevokedAt.Should().Be(Now.UtcDateTime);
        rows.Single(a => a.Id == retried.Value.Id).RevokedAt.Should().BeNull();
        rows.Single(a => a.Id == retried.Value.Id).Reason.Should().Be("second attempt");
        rows.Single(a => a.Id == onOtherTenant).RevokedAt.Should().BeNull();
        rows.Single(a => a.Id == otherOperatorsSession).RevokedAt.Should().BeNull();
        rows.Single(a => a.Id == staffAssignment).RevokedAt.Should().BeNull();
        rows.Where(a =>
                a.PrincipalId == principal
                && a.RoleId == supportRoleId
                && a.ScopeChannelId == tenant
                && a.RevokedAt == null
            )
            .Should()
            .ContainSingle();

        // The orphaned session's sid is revoked, so a token minted on it stops authenticating; no other is.
        await revocation.Received(1).RevokeAsync(orphaned, Arg.Any<CancellationToken>());
        await revocation.Received(1).RevokeAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task BeginTenantAccess_requires_a_justification()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:access");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        Result<TenantAccessGrantDto> result = await sut.BeginTenantAccessAsync(
            principal,
            tenant,
            new("  ", BreakGlass: false, null)
        );

        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task EndTenantAccess_revokes_own_grant_and_rejects_a_foreign_one()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:access");
        Guid other = SeedPrincipal(db, "tenant:access");
        Guid tenant = SeedTenant(db);
        db.IamRoles.Add(new() { Id = Guid.NewGuid(), Name = "platform-support" });
        await db.SaveChangesAsync();
        Result<TenantAccessGrantDto> grant = await sut.BeginTenantAccessAsync(
            principal,
            tenant,
            new("ticket", BreakGlass: false, null)
        );

        // Someone else cannot end my grant.
        (await sut.EndTenantAccessAsync(other, grant.Value.Id))
            .ErrorCode.Should()
            .Be("NOT_FOUND");

        // I can — and it is revoked in the store.
        (await sut.EndTenantAccessAsync(principal, grant.Value.Id))
            .IsSuccess.Should()
            .BeTrue();
        (await db.IamRoleAssignments.SingleAsync(a => a.Id == grant.Value.Id))
            .RevokedAt.Should()
            .Be(Now.UtcDateTime);

        // Ending it twice is NOT_FOUND (no longer active).
        (await sut.EndTenantAccessAsync(principal, grant.Value.Id))
            .ErrorCode.Should()
            .Be("NOT_FOUND");
    }

    [Fact]
    public async Task ListTenants_filters_by_status_and_GetTenant_returns_the_detail()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read", "tenant:suspend");
        Guid active = SeedTenant(db, "active_chan");
        Guid banned = SeedTenant(db, "banned_chan");
        await db.SaveChangesAsync();
        await sut.SuspendTenantAsync(principal, banned, new("platform_banned", "spam"));

        Result<PagedList<AdminTenantDto>> suspendedOnly = await sut.ListTenantsAsync(
            principal,
            new(null, "platform_banned", null, null),
            Page
        );
        suspendedOnly.Value.Items.Should().ContainSingle();
        suspendedOnly.Value.Items[0].Channel!.BroadcasterId.Should().Be(banned);

        Result<AdminTenantDetailDto> detail = await sut.GetTenantAsync(principal, active);
        detail.IsSuccess.Should().BeTrue(detail.ErrorMessage);
        detail.Value.Name.Should().Be("active_chan");
        detail.Value.Status.Should().Be("active");
        detail.Value.OwnerDisplayName.Should().Be("active_chan");
    }

    /// <summary>
    /// A person row for the tenant list: a user with one identity per <paramref name="providers"/> entry,
    /// optionally an auth session (a sign-in) and an owned channel. Returns the user id.
    /// </summary>
    private static Guid SeedPerson(
        AuthDbContext db,
        string username,
        string displayName,
        string[] providers,
        bool withSession,
        bool isBot = false,
        bool isAnonymized = false,
        string? channelName = null,
        Action<Channel>? configureChannel = null
    )
    {
        Guid userId = Guid.NewGuid();
        db.Users.Add(
            new()
            {
                Id = userId,
                Username = username,
                UsernameNormalized = username.ToLowerInvariant(),
                DisplayName = displayName,
                IsBot = isBot,
                IsAnonymized = isAnonymized,
            }
        );
        foreach (string provider in providers)
            db.UserIdentities.Add(
                new()
                {
                    UserId = userId,
                    Provider = provider,
                    ProviderUserId = $"{provider}-{username}",
                    ProviderUsername = username,
                }
            );
        if (withSession)
            db.AuthSessions.Add(
                new()
                {
                    UserId = userId,
                    ClientType = "web",
                    LastSeenAt = Now.UtcDateTime,
                    ExpiresAt = Now.UtcDateTime.AddDays(7),
                }
            );
        if (channelName is not null)
        {
            Channel channel = new()
            {
                Id = Guid.NewGuid(),
                OwnerUserId = userId,
                TwitchChannelId = $"tw-{channelName}",
                Name = channelName,
                NameNormalized = channelName.ToLowerInvariant(),
            };
            configureChannel?.Invoke(channel);
            db.Channels.Add(channel);
        }
        return userId;
    }

    [Fact]
    public async Task ListTenants_lists_a_viewer_who_signed_in_and_linked_two_platforms_with_no_channel()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        Guid viewer = SeedPerson(
            db,
            "linked_viewer",
            "Linked Viewer",
            [AuthEnums.Platform.Twitch, AuthEnums.Platform.YouTube],
            withSession: true
        );
        await db.SaveChangesAsync();

        Result<PagedList<AdminTenantDto>> result = await sut.ListTenantsAsync(
            principal,
            new(null, null, null, null),
            Page
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.TotalCount.Should().Be(1);
        AdminTenantDto row = result.Value.Items.Should().ContainSingle().Subject;
        row.UserId.Should().Be(viewer);
        row.Login.Should().Be("linked_viewer");
        row.DisplayName.Should().Be("Linked Viewer");
        row.Kind.Should().Be("viewer");
        row.Platforms.Should().Equal("twitch", "youtube");
        row.Channel.Should().BeNull();
    }

    [Fact]
    public async Task ListTenants_lists_a_streamer_once_with_the_channel_inside()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        DateTime suspendedAt = Now.UtcDateTime.AddHours(-3);
        Guid streamer = SeedPerson(
            db,
            "stream_er",
            "Stream Er",
            [AuthEnums.Platform.Twitch],
            withSession: true,
            channelName: "stream_er",
            configureChannel: c =>
            {
                c.Status = "suspended";
                c.BillingTierKey = "pro";
                c.IsLive = true;
                c.IsOnboarded = true;
                c.SuspendedAt = suspendedAt;
            }
        );
        await db.SaveChangesAsync();
        Guid channelId = (await db.Channels.SingleAsync(c => c.OwnerUserId == streamer)).Id;

        Result<PagedList<AdminTenantDto>> result = await sut.ListTenantsAsync(
            principal,
            new(null, null, null, null),
            Page
        );

        AdminTenantDto row = result.Value.Items.Should().ContainSingle().Subject;
        result.Value.TotalCount.Should().Be(1);
        row.UserId.Should().Be(streamer);
        row.Kind.Should().Be("streamer");
        row.Platforms.Should().Equal("twitch");
        row.Channel.Should().NotBeNull();
        row.Channel!.BroadcasterId.Should().Be(channelId);
        row.Channel.Name.Should().Be("stream_er");
        row.Channel.Status.Should().Be("suspended");
        row.Channel.BillingTierKey.Should().Be("pro");
        row.Channel.IsLive.Should().BeTrue();
        row.Channel.IsOnboarded.Should().BeTrue();
        row.Channel.SuspendedAt.Should().Be(suspendedAt);
    }

    [Fact]
    public async Task ListTenants_lists_every_platform_channel_inside_its_own_owners_row()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        Guid first = SeedStreamerWithTwoChannels(db, "first", youTubeLive: true);
        Guid second = SeedStreamerWithTwoChannels(db, "second", youTubeLive: false);
        await db.SaveChangesAsync();

        Result<PagedList<AdminTenantDto>> all = await sut.ListTenantsAsync(
            principal,
            new(null, null, null, null),
            Page
        );
        Result<PagedList<AdminTenantDto>> live = await sut.ListTenantsAsync(
            principal,
            new(null, null, true, null),
            Page
        );
        Result<PagedList<AdminTenantDto>> offline = await sut.ListTenantsAsync(
            principal,
            new(null, null, false, null),
            Page
        );

        all.Value.TotalCount.Should().Be(2, "a person is one row, however many channels they own");
        foreach ((Guid owner, string name) in new[] { (first, "first"), (second, "second") })
        {
            AdminTenantDto row = all.Value.Items.Single(i => i.UserId == owner);
            row.Channels.Select(c => (c.Provider, c.Name))
                .Should()
                .Equal(
                    (AuthEnums.Platform.Twitch, name),
                    (AuthEnums.Platform.YouTube, $"{name}yt")
                );
            row.Channel.Should().Be(row.Channels[0], "the main channel is the Twitch one");
        }
        live.Value.Items.Select(i => i.UserId).Should().Equal(first);
        offline
            .Value.Items.Select(i => i.UserId)
            .Should()
            .Equal([second], "live on YouTube is not offline");
    }

    /// <summary>A streamer whose offline Twitch channel was added after an older YouTube one.</summary>
    private static Guid SeedStreamerWithTwoChannels(
        AuthDbContext db,
        string login,
        bool youTubeLive
    )
    {
        Guid owner = SeedPerson(
            db,
            login,
            login,
            [AuthEnums.Platform.Twitch],
            withSession: true,
            channelName: login,
            configureChannel: c => c.CreatedAt = Now.UtcDateTime
        );
        db.Channels.Add(
            new()
            {
                OwnerUserId = owner,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = $"UC{login}",
                Name = $"{login}yt",
                NameNormalized = $"{login}yt",
                IsLive = youTubeLive,
                CreatedAt = Now.UtcDateTime.AddDays(-9),
            }
        );
        return owner;
    }

    [Fact]
    public async Task ListTenants_skips_chatters_bots_and_anonymized_people()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        SeedPerson(db, "plain_chatter", "Plain Chatter", ["twitch"], withSession: false);
        SeedPerson(db, "the_bot", "The Bot", ["twitch"], withSession: true, isBot: true);
        SeedPerson(
            db,
            "erased_one",
            "Erased One",
            ["twitch"],
            withSession: true,
            isAnonymized: true
        );
        SeedPerson(
            db,
            "bot_channel_owner",
            "Bot Channel Owner",
            ["twitch"],
            withSession: false,
            isBot: true,
            channelName: "bot_channel_owner"
        );
        Guid real = SeedPerson(db, "real_person", "Real Person", ["twitch"], withSession: true);
        await db.SaveChangesAsync();

        Result<PagedList<AdminTenantDto>> result = await sut.ListTenantsAsync(
            principal,
            new(null, null, null, null),
            Page
        );

        result.Value.TotalCount.Should().Be(1);
        result.Value.Items.Select(i => i.UserId).Should().Equal(real);
    }

    [Fact]
    public async Task ListTenants_counts_a_platform_principal_without_session_or_channel()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        Guid staff = SeedUser(db, "staff_member", isPlatformPrincipal: true);
        await db.SaveChangesAsync();

        Result<PagedList<AdminTenantDto>> result = await sut.ListTenantsAsync(
            principal,
            new(null, null, null, null),
            Page
        );

        AdminTenantDto row = result.Value.Items.Should().ContainSingle().Subject;
        row.UserId.Should().Be(staff);
        row.Kind.Should().Be("viewer");
        row.Platforms.Should().BeEmpty();
    }

    [Fact]
    public async Task ListTenants_search_matches_username_display_name_or_channel_name()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        Guid byLogin = SeedPerson(db, "zorblax", "Plain One", ["twitch"], withSession: true);
        Guid byDisplay = SeedPerson(db, "plain_two", "Quillfeather", ["twitch"], withSession: true);
        Guid byChannel = SeedPerson(
            db,
            "plain_three",
            "Plain Three",
            ["twitch"],
            withSession: true,
            channelName: "Mugwump_Plays"
        );
        SeedPerson(db, "nothing_alike", "Nothing Alike", ["twitch"], withSession: true);
        await db.SaveChangesAsync();

        async Task<List<Guid>> Ids(string search) =>
            (await sut.ListTenantsAsync(principal, new(search, null, null, null), Page))
                .Value.Items.Select(i => i.UserId)
                .ToList();

        (await Ids("ZORB")).Should().Equal(byLogin);
        (await Ids("quillF")).Should().Equal(byDisplay);
        (await Ids("mugwump")).Should().Equal(byChannel);
        (await Ids("no-such-person")).Should().BeEmpty();
    }

    [Fact]
    public async Task ListTenants_kind_filter_splits_streamers_from_viewers()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        Guid streamer = SeedPerson(
            db,
            "kind_streamer",
            "Kind Streamer",
            ["twitch"],
            withSession: true,
            channelName: "kind_streamer"
        );
        Guid viewer = SeedPerson(db, "kind_viewer", "Kind Viewer", ["youtube"], withSession: true);
        await db.SaveChangesAsync();

        async Task<List<Guid>> Ids(string? kind) =>
            (await sut.ListTenantsAsync(principal, new(null, null, null, kind), Page))
                .Value.Items.Select(i => i.UserId)
                .ToList();

        (await Ids("streamer")).Should().Equal(streamer);
        (await Ids("viewer")).Should().Equal(viewer);
        (await Ids(null)).Should().BeEquivalentTo([streamer, viewer]);
    }

    [Fact]
    public async Task ListTenants_status_and_live_filters_apply_to_the_channel_and_drop_viewers()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        Guid liveActive = SeedPerson(
            db,
            "live_active",
            "Live Active",
            ["twitch"],
            withSession: true,
            channelName: "live_active",
            configureChannel: c => c.IsLive = true
        );
        Guid offlineBanned = SeedPerson(
            db,
            "off_banned",
            "Off Banned",
            ["twitch"],
            withSession: true,
            channelName: "off_banned",
            configureChannel: c => c.Status = "platform_banned"
        );
        SeedPerson(db, "just_viewer", "Just Viewer", ["youtube"], withSession: true);
        await db.SaveChangesAsync();

        async Task<List<Guid>> Ids(string? status, bool? isLive) =>
            (await sut.ListTenantsAsync(principal, new(null, status, isLive, null), Page))
                .Value.Items.Select(i => i.UserId)
                .ToList();

        (await Ids("platform_banned", null)).Should().Equal(offlineBanned);
        (await Ids(null, true)).Should().Equal(liveActive);
        (await Ids(null, false)).Should().Equal(offlineBanned);
        (await Ids("active", true)).Should().Equal(liveActive);
        (await Ids("active", false)).Should().BeEmpty();
    }

    [Fact]
    public async Task ListTenants_pages_the_newest_person_first()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        Guid oldest = SeedPerson(db, "p_oldest", "Oldest", ["twitch"], withSession: true);
        Guid middle = SeedPerson(db, "p_middle", "Middle", ["twitch"], withSession: true);
        Guid newest = SeedPerson(db, "p_newest", "Newest", ["twitch"], withSession: true);
        await db.SaveChangesAsync();
        // The interceptor stamps CreatedAt on insert, so age the rows in a second write.
        (await db.Users.SingleAsync(u => u.Id == oldest)).CreatedAt = Now.UtcDateTime.AddDays(-3);
        (await db.Users.SingleAsync(u => u.Id == middle)).CreatedAt = Now.UtcDateTime.AddDays(-2);
        (await db.Users.SingleAsync(u => u.Id == newest)).CreatedAt = Now.UtcDateTime.AddDays(-1);
        await db.SaveChangesAsync();

        Result<PagedList<AdminTenantDto>> first = await sut.ListTenantsAsync(
            principal,
            new(null, null, null, null),
            new(PageSize: 2)
        );
        Result<PagedList<AdminTenantDto>> second = await sut.ListTenantsAsync(
            principal,
            new(null, null, null, null),
            new(2, 2)
        );

        first.Value.TotalCount.Should().Be(3);
        first.Value.Items.Select(i => i.UserId).Should().Equal(newest, middle);
        second.Value.Items.Select(i => i.UserId).Should().Equal(oldest);
    }

    [Fact]
    public async Task SearchAudit_filters_by_permission_and_target()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "audit:read", "tenant:suspend");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();
        // Produce real audit rows through the real path.
        await sut.SuspendTenantAsync(principal, tenant, new("suspended", "x"));

        Result<PagedList<IamAuditEntryDto>> result = await sut.SearchAuditAsync(
            principal,
            new(null, tenant, "tenant:suspend", null, null, null),
            Page
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.Items.Should().ContainSingle();
        result.Value.Items[0].Permission.Should().Be("tenant:suspend");
        result.Value.Items[0].TargetBroadcasterId.Should().Be(tenant);
        result.Value.Items[0].Outcome.Should().Be("Allowed");
    }

    [Fact]
    public async Task StartImpersonation_mints_a_target_scoped_token_that_never_leaks_the_operators_admin_role()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();

        // A platform-marked admin (whose OWN login would carry the `admin` role) acting as a plain viewer.
        Guid adminUserId = SeedUser(db, "operator", isPlatformPrincipal: true);
        Guid principal = SeedPrincipalFor(db, adminUserId, "operator", "user:impersonate");
        Guid targetUserId = SeedUser(db, "viewer", isPlatformPrincipal: false);
        // The grant's expiry gates the SESSION check via PlatformAdminService's fake clock ("Now"), but
        // also clamps the minted JWT's `exp` — and JWT validation below runs on the REAL system clock
        // (Jwt() uses TimeProvider.System), so the clamp cap must be in the real future too.
        Guid grant = SeedOpenGrant(db, principal, DateTime.UtcNow.AddHours(1), targetUserId);
        await db.SaveChangesAsync();

        Result<ImpersonationTokenDto> result = await sut.StartImpersonationAsync(
            principal,
            targetUserId,
            grant,
            "repro ticket 42"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.User.Id.Should().Be(targetUserId.ToString());
        result.Value.SessionId.Should().Be(grant);

        // Decode: identity + roles are the TARGET's.
        JwtTokenService verifier = Jwt();
        ClaimsPrincipal token = (
            await verifier.ValidateAccessTokenAsync(result.Value.AccessToken)
        )!;
        token.FindFirstValue(ClaimTypes.NameIdentifier).Should().Be(targetUserId.ToString());
        List<string> roles = [.. token.FindAll(ClaimTypes.Role).Select(c => c.Value)];
        roles.Should().ContainSingle().Which.Should().Be("user");
        roles
            .Should()
            .NotContain(
                "admin",
                "the operator's admin role must never ride an impersonation token"
            );

        // sid is the backing grant id itself — ending the grant revokes exactly this token's session.
        token.FindFirstValue(JwtTokenService.SessionClaim).Should().Be(grant.ToString());

        // The operator is named ONLY on the non-authoritative `act` claim (read raw — no auth path reads it).
        JsonWebToken raw = new JsonWebTokenHandler().ReadJsonWebToken(result.Value.AccessToken);
        raw.Claims.Should()
            .ContainSingle(c => c.Type == JwtTokenService.ActorClaim)
            .Which.Value.Should()
            .Be(adminUserId.ToString());

        // The returned expiry is the token's own `exp` — an access-only token (no refresh minted).
        result.Value.ExpiresAt.Should().Be(raw.ValidTo);

        // The audited authorize named WHO was impersonated AND under WHICH session in ONE audit row.
        IamAuditLog audit = await db.IamAuditLogs.SingleAsync(a =>
            a.Permission == "user:impersonate"
        );
        audit.TargetResource.Should().Be($"user:{targetUserId}|session:{grant}");
        audit.Justification.Should().Be("repro ticket 42");
        audit.Outcome.Should().Be(IamOutcome.Allowed);
    }

    [Fact]
    public async Task StartImpersonation_carries_the_targets_admin_role_when_the_target_is_itself_an_admin()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid adminUserId = SeedUser(db, "operator", isPlatformPrincipal: true);
        Guid principal = SeedPrincipalFor(db, adminUserId, "operator", "user:impersonate");
        // The TARGET is itself a platform principal — the token must reflect the TARGET's roles, so `admin` IS present.
        Guid targetAdminId = SeedUser(db, "coadmin", isPlatformPrincipal: true);
        // Real-clock expiry — see the note in the previous test (validates against TimeProvider.System).
        Guid grant = SeedOpenGrant(db, principal, DateTime.UtcNow.AddHours(1), targetAdminId);
        await db.SaveChangesAsync();

        Result<ImpersonationTokenDto> result = await sut.StartImpersonationAsync(
            principal,
            targetAdminId,
            grant,
            "audit the co-admin"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        JwtTokenService verifier = Jwt();
        ClaimsPrincipal token = (
            await verifier.ValidateAccessTokenAsync(result.Value.AccessToken)
        )!;
        token
            .FindAll(ClaimTypes.Role)
            .Select(c => c.Value)
            .Should()
            .BeEquivalentTo(["user", "admin"]);
    }

    [Fact]
    public async Task StartImpersonation_without_the_permission_is_forbidden_audited_and_mints_no_token()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid unpermitted = SeedPrincipal(db, "tenant:read"); // holds a key, but not user:impersonate
        Guid targetUserId = SeedUser(db, "viewer", isPlatformPrincipal: false);
        await db.SaveChangesAsync();

        Result<ImpersonationTokenDto> denied = await sut.StartImpersonationAsync(
            unpermitted,
            targetUserId,
            Guid.NewGuid(), // no grant exists at all — permission is checked (and denied) first regardless
            "no key"
        );

        denied.IsFailure.Should().BeTrue();
        denied.ErrorCode.Should().Be("FORBIDDEN");
        (await db.IamAuditLogs.SingleAsync(a => a.Permission == "user:impersonate"))
            .Outcome.Should()
            .Be(IamOutcome.Denied);
    }

    [Fact]
    public async Task StartImpersonation_requires_a_justification_and_a_known_target()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid targetUserId = SeedUser(db, "viewer", isPlatformPrincipal: false);
        Guid grant = SeedOpenGrant(db, principal, Now.UtcDateTime.AddHours(1), targetUserId);
        await db.SaveChangesAsync();

        (await sut.StartImpersonationAsync(principal, targetUserId, grant, "   "))
            .ErrorCode.Should()
            .Be("VALIDATION_FAILED");

        (await sut.StartImpersonationAsync(principal, Guid.NewGuid(), grant, "unknown target"))
            .ErrorCode.Should()
            .Be("NOT_FOUND");
    }

    [Fact]
    public async Task StartImpersonation_without_an_open_support_session_is_refused()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid targetUserId = SeedUser(db, "viewer", isPlatformPrincipal: false);
        await db.SaveChangesAsync();

        // No grant at all.
        (await sut.StartImpersonationAsync(principal, targetUserId, Guid.NewGuid(), "no session"))
            .ErrorCode.Should()
            .Be("SESSION_REQUIRED");

        // An EXPIRED grant does not count as open.
        Guid expired = SeedOpenGrant(db, principal, Now.UtcDateTime.AddMinutes(-1), targetUserId);
        await db.SaveChangesAsync();
        (await sut.StartImpersonationAsync(principal, targetUserId, expired, "expired session"))
            .ErrorCode.Should()
            .Be("SESSION_REQUIRED");
    }

    [Fact]
    public async Task StartImpersonation_clamps_the_token_expiry_to_the_sessions_remaining_time()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid targetUserId = SeedUser(db, "viewer", isPlatformPrincipal: false);
        // The support session expires in 5 minutes — far shorter than the configured 60-minute JWT lifetime.
        DateTime sessionExpiry = Now.UtcDateTime.AddMinutes(5);
        Guid grant = SeedOpenGrant(db, principal, sessionExpiry, targetUserId);
        await db.SaveChangesAsync();

        Result<ImpersonationTokenDto> result = await sut.StartImpersonationAsync(
            principal,
            targetUserId,
            grant,
            "short session"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.ExpiresAt.Should().Be(sessionExpiry);
    }

    [Fact]
    public async Task EndImpersonation_revokes_the_sid_so_the_same_token_stops_authenticating()
    {
        (PlatformAdminService sut, AuthDbContext db, _, ISessionRevocationService revocation, _) =
            Build();
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid targetUserId = SeedUser(db, "viewer", isPlatformPrincipal: false);
        Guid grant = SeedOpenGrant(db, principal, Now.UtcDateTime.AddHours(1), targetUserId);
        await db.SaveChangesAsync();
        Result<ImpersonationTokenDto> started = await sut.StartImpersonationAsync(
            principal,
            targetUserId,
            grant,
            "ticket"
        );
        started.IsSuccess.Should().BeTrue(started.ErrorMessage);

        Result ended = await sut.EndImpersonationAsync(principal, grant);

        ended.IsSuccess.Should().BeTrue(ended.ErrorMessage);
        (await db.IamRoleAssignments.SingleAsync(a => a.Id == grant))
            .RevokedAt.Should()
            .Be(Now.UtcDateTime);
        // The exact `sid` the minted token carries (the grant id) was handed to the revocation store —
        // the SAME token now fails SessionRevocationCheck on its next request.
        await revocation.Received(1).RevokeAsync(grant, Arg.Any<CancellationToken>());

        // Ending it twice is NOT_FOUND (no longer active).
        (await sut.EndImpersonationAsync(principal, grant))
            .ErrorCode.Should()
            .Be("NOT_FOUND");
    }

    [Fact]
    public async Task Impersonation_works_on_self_host_for_a_permitted_principal_with_an_open_grant()
    {
        // Deployment mode is NOT a gate: the permission, the open time-boxed grant, the justification and the
        // audit row are what make an act-as safe, and they apply identically on a self-hosted instance.
        (PlatformAdminService sut, AuthDbContext db, _, ISessionRevocationService revocation, _) =
            Build(DeploymentMode.SelfHostFull);
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid targetUserId = SeedUser(db, "viewer", isPlatformPrincipal: false);
        Guid grant = SeedOpenGrant(db, principal, Now.UtcDateTime.AddHours(1), targetUserId);
        await db.SaveChangesAsync();

        Result<ImpersonationTokenDto> started = await sut.StartImpersonationAsync(
            principal,
            targetUserId,
            grant,
            "self-host support"
        );

        started.IsSuccess.Should().BeTrue(started.ErrorMessage);
        started.Value.SessionId.Should().Be(grant);
        started.Value.User.Id.Should().Be(targetUserId.ToString());
        started.Value.AccessToken.Should().NotBeNullOrWhiteSpace();

        Result ended = await sut.EndImpersonationAsync(principal, grant);

        ended.IsSuccess.Should().BeTrue(ended.ErrorMessage);
        (await db.IamRoleAssignments.SingleAsync(a => a.Id == grant))
            .RevokedAt.Should()
            .Be(Now.UtcDateTime);
        await revocation.Received(1).RevokeAsync(grant, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Impersonation_is_denied_for_a_non_owner_platform_principal_on_SaaS()
    {
        // platform-support no longer bundles user:impersonate (S089a) — a support principal holding
        // every OTHER support key is still denied the ability to mint an impersonation token.
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid support = SeedPrincipal(db, "tenant:read", "tenant:access", "audit:read");
        Guid targetUserId = SeedUser(db, "viewer", isPlatformPrincipal: false);
        Guid grant = SeedOpenGrant(db, support, Now.UtcDateTime.AddHours(1), targetUserId);
        await db.SaveChangesAsync();

        (await sut.StartImpersonationAsync(support, targetUserId, grant, "not the owner"))
            .ErrorCode.Should()
            .Be("FORBIDDEN");
    }

    // ─── V-A1: act-as is scoped to the support session's channel ──────────────

    [Fact]
    public async Task StartImpersonation_refuses_a_target_who_does_not_belong_to_the_sessions_channel()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid member = SeedUser(db, "member", isPlatformPrincipal: false);
        Guid outsider = SeedUser(db, "outsider", isPlatformPrincipal: false);
        // The session covers a channel `member` belongs to; `outsider` has no tie to it at all.
        Guid grant = SeedOpenGrant(db, principal, Now.UtcDateTime.AddHours(1), member);
        await db.SaveChangesAsync();

        Result<ImpersonationTokenDto> refused = await sut.StartImpersonationAsync(
            principal,
            outsider,
            grant,
            "ticket for another channel"
        );

        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be("TARGET_OUTSIDE_SESSION");
        bus.Published.OfType<ImpersonationStartedEvent>()
            .Should()
            .BeEmpty("no act-as session may start for a user the grant does not cover");
    }

    [Fact]
    public async Task StartImpersonation_refuses_a_session_that_names_no_channel()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid target = SeedUser(db, "viewer", isPlatformPrincipal: false);
        Guid unscoped = db
            .IamRoleAssignments.Add(
                new()
                {
                    PrincipalId = principal,
                    AssignedByPrincipalId = principal,
                    ExpiresAt = Now.UtcDateTime.AddHours(1),
                    Reason = "no channel",
                }
            )
            .Entity.Id;
        await db.SaveChangesAsync();

        (await sut.StartImpersonationAsync(principal, target, unscoped, "no channel"))
            .ErrorCode.Should()
            .Be("TARGET_OUTSIDE_SESSION");
    }

    [Fact]
    public async Task StartImpersonation_accepts_a_moderator_of_the_sessions_channel_and_names_them_on_the_token()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid tenant = SeedTenant(db, "modded_chan");
        Guid moderator = SeedUser(db, "the_mod", isPlatformPrincipal: false);
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = tenant,
                UserId = moderator,
                ManagementRole = ManagementRole.Moderator,
                GrantedAt = Now.UtcDateTime,
            }
        );
        Guid grant = db
            .IamRoleAssignments.Add(
                new()
                {
                    PrincipalId = principal,
                    AssignedByPrincipalId = principal,
                    ScopeChannelId = tenant,
                    ExpiresAt = Now.UtcDateTime.AddHours(1),
                    Reason = "mod view",
                }
            )
            .Entity.Id;
        await db.SaveChangesAsync();

        Result<ImpersonationTokenDto> result = await sut.StartImpersonationAsync(
            principal,
            moderator,
            grant,
            "reproduce the moderator view"
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.User.Id.Should().Be(moderator.ToString());
        JsonWebToken raw = new JsonWebTokenHandler().ReadJsonWebToken(result.Value.AccessToken);
        // The moderator owns no channel, exactly like their own login: no tenant claim.
        raw.Claims.Should().NotContain(c => c.Type == JwtTokenService.TenantClaim);
        bus.Published.OfType<ImpersonationStartedEvent>()
            .Should()
            .ContainSingle()
            .Which.TargetUserId.Should()
            .Be(moderator);
    }

    [Fact]
    public async Task EndImpersonation_by_the_operator_revokes_the_row_and_publishes_the_ended_event_naming_the_target()
    {
        (PlatformAdminService sut, AuthDbContext db, RecordingEventBus bus, _, _) = Build();
        Guid principal = SeedPrincipal(db, "user:impersonate");
        Guid target = SeedUser(db, "viewer", isPlatformPrincipal: false);
        Guid grant = SeedOpenGrant(db, principal, Now.UtcDateTime.AddHours(1), target);
        await db.SaveChangesAsync();
        (await sut.StartImpersonationAsync(principal, target, grant, "ticket"))
            .IsSuccess.Should()
            .BeTrue();

        Result ended = await sut.EndImpersonationAsync(principal, grant);

        ended.IsSuccess.Should().BeTrue(ended.ErrorMessage);
        (await db.IamRoleAssignments.SingleAsync(a => a.Id == grant))
            .RevokedAt.Should()
            .NotBeNull();
        ImpersonationEndedEvent endedEvent = bus
            .Published.OfType<ImpersonationEndedEvent>()
            .Should()
            .ContainSingle()
            .Subject;
        endedEvent.AccessGrantId.Should().Be(grant);
        endedEvent.OperatorPrincipalId.Should().Be(principal);
        endedEvent.TargetUserId.Should().Be(target);
    }

    [Fact]
    public async Task ListTenantMembers_returns_owner_first_then_every_member_kind_with_role_names_and_filters_by_search()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read");
        Guid tenant = SeedTenant(db, "zz_owner");
        Guid editor = SeedUser(db, "an_editor", isPlatformPrincipal: false);
        Guid vip = SeedUser(db, "b_vip", isPlatformPrincipal: false);
        Guid viewer = SeedUser(db, "c_viewer", isPlatformPrincipal: false);
        Guid stranger = SeedUser(db, "d_stranger", isPlatformPrincipal: false);
        Guid otherTenant = SeedTenant(db, "other_chan");
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = tenant,
                UserId = editor,
                ManagementRole = ManagementRole.Editor,
                GrantedAt = Now.UtcDateTime,
            }
        );
        db.ChannelCommunityStandings.Add(
            new()
            {
                BroadcasterId = tenant,
                UserId = vip,
                Standing = CommunityStanding.Vip,
            }
        );
        db.ViewerProfiles.Add(
            new()
            {
                BroadcasterId = tenant,
                ViewerUserId = viewer,
                ViewerTwitchUserId = "tw-viewer",
            }
        );
        // A tie to ANOTHER tenant never leaks into this one.
        db.ChannelMemberships.Add(
            new()
            {
                BroadcasterId = otherTenant,
                UserId = stranger,
                ManagementRole = ManagementRole.Moderator,
                GrantedAt = Now.UtcDateTime,
            }
        );
        await db.SaveChangesAsync();

        Result<PagedList<TenantMemberDto>> all = await sut.ListTenantMembersAsync(
            principal,
            tenant,
            null,
            Page
        );

        all.IsSuccess.Should().BeTrue(all.ErrorMessage);
        all.Value.TotalCount.Should().Be(4);
        all.Value.Items.Select(m => (m.Username, m.Relation, m.ManagementRole, m.CommunityStanding))
            .Should()
            .Equal(
                ("zz_owner", "owner", "Broadcaster", null),
                ("an_editor", "manager", "Editor", null),
                ("b_vip", "community", null, "Vip"),
                ("c_viewer", "viewer", null, null)
            );

        Result<PagedList<TenantMemberDto>> searched = await sut.ListTenantMembersAsync(
            principal,
            tenant,
            "VIP",
            Page
        );
        searched.Value.Items.Should().ContainSingle().Which.UserId.Should().Be(vip);
    }

    [Fact]
    public async Task ListTenantMembers_without_tenant_read_is_forbidden()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "audit:read");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        (await sut.ListTenantMembersAsync(principal, tenant, null, Page))
            .ErrorCode.Should()
            .Be("FORBIDDEN");
    }

    // ─── S-ADMIN-3: per-tenant quota overrides ──────────────────────────────────

    [Fact]
    public async Task SetTenantLimitOverride_persists_a_row_the_quota_service_can_read_back()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:quota:manage");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        Result<TenantLimitOverrideDto> result = await sut.SetTenantLimitOverrideAsync(
            principal,
            tenant,
            new SetTenantLimitOverrideRequest("custom_commands", 5000, "negotiated exception", null)
        );

        result.IsSuccess.Should().BeTrue();
        Domain.Billing.Entities.TenantLimitOverride? persisted =
            await db.TenantLimitOverrides.FirstOrDefaultAsync(o =>
                o.BroadcasterId == tenant && o.LimitKey == "custom_commands"
            );
        persisted.Should().NotBeNull();
        persisted.LimitValue.Should().Be(5000);
        persisted.GrantedByPrincipalId.Should().Be(principal);
    }

    [Fact]
    public async Task SetTenantLimitOverride_without_the_permission_is_forbidden_and_writes_nothing()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:read"); // no tenant:quota:manage
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        Result<TenantLimitOverrideDto> result = await sut.SetTenantLimitOverrideAsync(
            principal,
            tenant,
            new SetTenantLimitOverrideRequest("custom_commands", 5000, "should not land", null)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("FORBIDDEN");
        (await db.TenantLimitOverrides.AnyAsync(o => o.BroadcasterId == tenant)).Should().BeFalse();
    }

    [Fact]
    public async Task ClearTenantLimitOverride_soft_deletes_the_row()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:quota:manage");
        Guid tenant = SeedTenant(db);
        db.TenantLimitOverrides.Add(
            new()
            {
                BroadcasterId = tenant,
                LimitKey = "custom_commands",
                LimitValue = 5000,
                Reason = "temp",
                GrantedByPrincipalId = principal,
            }
        );
        await db.SaveChangesAsync();

        Result result = await sut.ClearTenantLimitOverrideAsync(
            principal,
            tenant,
            "custom_commands"
        );

        result.IsSuccess.Should().BeTrue();
        Domain.Billing.Entities.TenantLimitOverride cleared =
            await db.TenantLimitOverrides.SingleAsync(o => o.BroadcasterId == tenant);
        cleared.DeletedAt.Should().NotBeNull();
        cleared.DeletedBy.Should().Be(principal);
    }

    // ─── S-ADMIN-3: force a re-migration ─────────────────────────────────────────

    [Fact]
    public async Task ForceRemigration_requires_the_permission_and_a_justification()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, IDatabaseMigrator migrator) = Build();
        Guid principal = SeedPrincipal(db, "tenant:remigrate");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();
        migrator
            .GetPendingMigrationsAsync(Arg.Any<CancellationToken>())
            .Returns(
                Task.FromResult<IReadOnlyList<string>>(["20260101_pending"]),
                Task.FromResult<IReadOnlyList<string>>([])
            );

        Result<TenantRemigrationResultDto> blank = await sut.ForceRemigrationAsync(
            principal,
            tenant,
            ""
        );
        blank.IsFailure.Should().BeTrue();
        blank.ErrorCode.Should().Be("VALIDATION_FAILED");

        Result<TenantRemigrationResultDto> forbidden = await sut.ForceRemigrationAsync(
            Guid.NewGuid(),
            tenant,
            "recovering a skipped deploy step"
        );
        forbidden.IsFailure.Should().BeTrue();
        forbidden.ErrorCode.Should().Be("FORBIDDEN");

        Result<TenantRemigrationResultDto> ok = await sut.ForceRemigrationAsync(
            principal,
            tenant,
            "recovering a skipped deploy step"
        );
        ok.IsSuccess.Should().BeTrue();
        ok.Value.MigrationsAppliedThisCall.Should().Contain("20260101_pending");
        ok.Value.StillPending.Should().BeEmpty();
        await migrator.Received(1).MigrateAsync(Arg.Any<CancellationToken>());
    }

    // ─── S-ADMIN-3: erase a tenant whole ─────────────────────────────────────────

    [Fact]
    public async Task PreviewEraseTenant_requires_the_dedicated_key_and_a_known_tenant()
    {
        // ChannelDeletePreviewService's real counting behavior (every tenant-scoped table, real row counts,
        // no leakage across tenants) is proved exhaustively by ChannelDeleteBlastRadiusTests +
        // ChannelBlastRadiusSourcesCompletenessTests against its own full-model harness; this proves the
        // ADMIN gate wrapping it: the dedicated key is required, and a permission denial / unknown tenant is
        // both reached WITHOUT ever running the row-count pass (real assertion, not a mock check).
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:erase");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        // tenant:access alone (a support-visit key) must NOT unlock the preview of the most destructive
        // tenant action — it is gated on the dedicated tenant:erase key.
        Guid supportOnly = SeedPrincipal(db, "tenant:access");
        await db.SaveChangesAsync();
        (await sut.PreviewEraseTenantAsync(supportOnly, tenant)).ErrorCode.Should().Be("FORBIDDEN");

        (await sut.PreviewEraseTenantAsync(principal, Guid.NewGuid()))
            .ErrorCode.Should()
            .Be("CHANNEL_NOT_FOUND");
    }

    [Fact]
    public async Task EraseTenant_soft_deletes_the_channel_and_is_refused_without_justification()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid principal = SeedPrincipal(db, "tenant:erase");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        Result blank = await sut.EraseTenantAsync(principal, tenant, "");
        blank.IsFailure.Should().BeTrue();
        blank.ErrorCode.Should().Be("VALIDATION_FAILED");
        Channel untouched = await db.Channels.SingleAsync(c => c.Id == tenant);
        untouched.DeletedAt.Should().BeNull();

        Result erased = await sut.EraseTenantAsync(
            principal,
            tenant,
            "owner requested offboarding"
        );
        erased.IsSuccess.Should().BeTrue();

        // Soft delete — the house default, reversible for the restore window: DeletedAt stamped and the bot
        // stopped serving the channel (Enabled = false), not a hard row delete.
        Channel tombstone = await db.Channels.SingleAsync(c => c.Id == tenant);
        tombstone.DeletedAt.Should().NotBeNull();
        tombstone.Enabled.Should().BeFalse();
    }

    [Fact]
    public async Task ExportTenant_is_forbidden_without_the_dedicated_key_and_refuses_an_unknown_tenant()
    {
        (PlatformAdminService sut, AuthDbContext db, _, _, _) = Build();
        Guid supportOnly = SeedPrincipal(db, "tenant:access"); // not tenant:erase
        Guid principal = SeedPrincipal(db, "tenant:erase");
        Guid tenant = SeedTenant(db);
        await db.SaveChangesAsync();

        (await sut.ExportTenantAsync(supportOnly, tenant)).ErrorCode.Should().Be("FORBIDDEN");
        (await sut.ExportTenantAsync(principal, Guid.NewGuid())).ErrorCode.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task TenantExport_builds_a_json_document_naming_the_tenants_own_rows()
    {
        // TenantExport is the mechanism ExportTenantAsync delegates to. AuthDbContext maps a focused subset
        // of the full model (S004d), so this exercises the SAME production code over the one table it
        // actually maps, mirroring ChannelDeleteBlastRadiusTests' own pattern for the sibling preview.
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid tenant = SeedTenant(db);
        db.Commands.Add(
            new()
            {
                BroadcasterId = tenant,
                Name = "exportme",
                NameNormalized = "exportme",
                TemplateResponse = "hi",
            }
        );
        await db.SaveChangesAsync();

        string document = await TenantExport.BuildAsync(
            db,
            tenant,
            Now.UtcDateTime,
            [typeof(Command)],
            CancellationToken.None
        );

        document.Should().Contain("exportme");
        document.Should().Contain(tenant.ToString());
    }
}
