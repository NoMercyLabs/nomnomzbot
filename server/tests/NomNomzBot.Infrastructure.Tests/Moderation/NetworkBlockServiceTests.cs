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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Automation.Entities;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Entities;
using NomNomzBot.Infrastructure.AutomationApi;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Moderation;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Platform.Caching;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// The network-wide block desk (S-ADMIN-8b) against a real database: the blast-radius preview is real
/// counts, applying fails closed on a stale preview, the block is enforced network-wide (read as a global
/// flag, not a per-tenant row), lifting reverses the real Twitch bans and stays honest on a partial
/// outcome, and the capability requires both the permission and a justification, held only by a NAMED
/// operator rather than granted wholesale by a broad role.
/// </summary>
public sealed class NetworkBlockServiceTests : IDisposable
{
    private static readonly Guid TenantA = Guid.Parse("0199e000-0000-7000-8000-0000000000a1");
    private static readonly Guid TenantB = Guid.Parse("0199e000-0000-7000-8000-0000000000b1");
    private static readonly Guid TenantC = Guid.Parse("0199e000-0000-7000-8000-0000000000c1");
    private static readonly Guid OperatorId = Guid.Parse("0199e000-0000-7000-8000-000000000d01");
    private static readonly Guid OtherPrincipalId = Guid.Parse(
        "0199e000-0000-7000-8000-000000000d02"
    );
    private static readonly Guid TargetUserId = Guid.Parse("0199e000-0000-7000-8000-000000000e01");
    private const string TargetTwitchId = "troll-99";
    private static readonly DateTimeOffset Now = new(2026, 9, 6, 12, 0, 0, TimeSpan.Zero);
    private const string Why = "Ticket #9001 — coordinated cross-channel raid harassment.";

    private readonly SqliteConnection _connection;
    private readonly FakeTimeProvider _time = new(Now);

    public NetworkBlockServiceTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        using AppDbContext db = NewDbContext();
        db.Database.EnsureCreated();
        db.Database.ExecuteSqlRaw("PRAGMA foreign_keys = OFF;");

        // Tenant C is owned outright by the target actor; A and B are owned by unrelated streamers and the
        // actor is merely present there via community standing (added below).
        foreach (
            (Guid id, string name, Guid ownerUserId) in new[]
            {
                (TenantA, "channel-a", Guid.NewGuid()),
                (TenantB, "channel-b", Guid.NewGuid()),
                (TenantC, "channel-c", TargetUserId),
            }
        )
        {
            db.Channels.Add(
                new Channel
                {
                    Id = id,
                    OwnerUserId = ownerUserId,
                    Provider = AuthEnums.Platform.Twitch,
                    ExternalChannelId = $"ext-{name}",
                    Name = name,
                    NameNormalized = name,
                    AcceptsNetworkBlocks = true,
                }
            );
        }

        db.Users.Add(
            new User
            {
                Id = TargetUserId,
                TwitchUserId = TargetTwitchId,
                Username = "Troll99",
                UsernameNormalized = "troll99",
                DisplayName = "Troll99",
            }
        );

        // A real, everyone-floor Gate-2 action — the enforcement tests prove the network block denies it
        // even though the action itself requires no special standing.
        db.ActionDefinitions.Add(
            new ActionDefinition
            {
                ActionKey = "chat:send-command",
                Plane = AuthPlane.Community,
                DefaultLevel = 0,
                FloorLevel = 0,
                FloorTier = DangerTier.Low,
                IsGrantableViaPermit = false,
            }
        );

        // The actor is present (via community standing) in Tenant A and Tenant B, and owns Tenant C's
        // channel outright (seeded above) — three tenants total, the exact blast radius the preview
        // must name.
        db.ChannelCommunityStandings.AddRange(
            new ChannelCommunityStanding
            {
                BroadcasterId = TenantA,
                UserId = TargetUserId,
                Standing = CommunityStanding.Everyone,
            },
            new ChannelCommunityStanding
            {
                BroadcasterId = TenantB,
                UserId = TargetUserId,
                Standing = CommunityStanding.Everyone,
            }
        );
        db.SaveChanges();
    }

    private AppDbContext NewDbContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options);

    private static (NetworkBlockService Sut, ITwitchModerationApi Twitch) NewService(
        AppDbContext db,
        DeploymentMode mode = DeploymentMode.Saas
    ) => NewService(db, NewSessions(db).Sessions, mode);

    /// <summary>The real session stack: sessions and refresh tokens in the database, revoked sids in the store.</summary>
    private static (SessionService Sessions, SessionRevocationService Revocation) NewSessions(
        AppDbContext db
    )
    {
        IConfiguration config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["Jwt:Secret"] = "super-secret-key-that-is-at-least-32-bytes-long!",
                    ["Jwt:Issuer"] = "nomnomzbot",
                    ["Jwt:Audience"] = "nomnomzbot",
                }
            )
            .Build();
        SessionRevocationService revocation = new(
            new MemoryCacheService(
                new MemoryCache(new MemoryCacheOptions()),
                NullLogger<MemoryCacheService>.Instance
            ),
            new MemoryCache(new MemoryCacheOptions()),
            config
        );
        SessionService sessions = new(
            db,
            new JwtTokenService(config, TimeProvider.System),
            revocation,
            new RecordingEventBus(),
            TimeProvider.System,
            NullLogger<SessionService>.Instance
        );
        return (sessions, revocation);
    }

    private static (NetworkBlockService Sut, ITwitchModerationApi Twitch) NewService(
        AppDbContext db,
        ISessionService sessions,
        DeploymentMode mode = DeploymentMode.Saas
    )
    {
        ITwitchModerationApi twitch = Substitute.For<ITwitchModerationApi>();
        twitch
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchBanResult("b", "b", TargetTwitchId, DateTimeOffset.UnixEpoch, null)
                )
            );
        twitch
            .UnbanUserAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        NetworkBlockService sut = new(
            db,
            new PlatformIamService(db, new RecordingEventBus(), TimeProvider.System, new(mode)),
            twitch,
            sessions,
            new FakeTimeProvider(Now),
            NullLogger<NetworkBlockService>.Instance
        );
        return (sut, twitch);
    }

    /// <summary>Seeds an operator IAM principal holding exactly <paramref name="permissionKeys"/>.</summary>
    private static void SeedOperator(
        AppDbContext db,
        Guid principalId,
        params string[] permissionKeys
    )
    {
        db.IamPrincipals.Add(
            new()
            {
                Id = principalId,
                PrincipalType = IamPrincipalType.Employee,
                Name = $"operator-{principalId}",
                IsActive = true,
            }
        );
        if (permissionKeys.Length == 0)
        {
            db.SaveChanges();
            return;
        }

        Guid roleId = Guid.NewGuid();
        db.IamRoles.Add(new() { Id = roleId, Name = $"role-{roleId}" });
        foreach (string key in permissionKeys)
        {
            Guid permissionId = Guid.NewGuid();
            db.IamPermissions.Add(
                new()
                {
                    Id = permissionId,
                    Key = key,
                    Category = IamCategory.Tenant,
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
        db.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Apply_AgainstTheBot_IsRefused_WithNoBanAndNoBlockRecord()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
        seed.BotAccounts.Add(
            new()
            {
                IdentityType = "platform",
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = TargetTwitchId,
                BotUsername = "nomnomz",
            }
        );
        seed.SaveChanges();

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);

        Result<NetworkBlockDto> result = await sut.ApplyAsync(
            OperatorId,
            new ApplyNetworkBlockRequest(TargetTwitchId, "raid", Why, 3)
        );

        result.ErrorCode.Should().Be("CANNOT_MODERATE_BOT");
        (await db.NetworkBlocks.CountAsync()).Should().Be(0);
        twitch.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Apply_SkipsTheChannelTheTargetStreams_AndBansTheOthers()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
        seed.Channels.Single(c => c.Id == TenantC).TwitchChannelId = TargetTwitchId;
        seed.SaveChanges();

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);

        Result<NetworkBlockDto> result = await sut.ApplyAsync(
            OperatorId,
            new ApplyNetworkBlockRequest(TargetTwitchId, "raid", Why, 3)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.ChannelCount.Should().Be(2);
        await twitch
            .DidNotReceive()
            .BanUserAsync(
                TenantC,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        await twitch
            .Received(1)
            .BanUserAsync(TenantA, TargetTwitchId, "raid", Arg.Any<CancellationToken>());
    }

    // ---- The blast-radius preview is real, and apply fails closed on a stale one ---------------------

    [Fact]
    public async Task Preview_NamesTheRealTenantsAndCount_ForAnActorPresentInThree()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, _) = NewService(db);

        Result<NetworkBlockPreviewDto> preview = await sut.PreviewAsync(
            OperatorId,
            TargetTwitchId,
            Why
        );

        preview.IsSuccess.Should().BeTrue(preview.ErrorMessage);
        preview.Value.TenantCount.Should().Be(3);
        preview
            .Value.Tenants.Select(t => t.BroadcasterId)
            .Should()
            .BeEquivalentTo([TenantA, TenantB, TenantC]);
        preview.Value.TargetUserId.Should().Be(TargetUserId);
    }

    [Fact]
    public async Task Apply_WithTheFreshCount_BansEveryTenantAndPersistsTheBlock()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);

        Result<NetworkBlockDto> result = await sut.ApplyAsync(
            OperatorId,
            new ApplyNetworkBlockRequest(TargetTwitchId, "cross-channel raid", Why, 3)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.TenantCount.Should().Be(3);
        result.Value.ChannelCount.Should().Be(3);
        result.Value.Status.Should().Be(NetworkBlockStatus.Active);
        result.Value.AppliedByPrincipalId.Should().Be(OperatorId);

        await twitch
            .Received(1)
            .BanUserAsync(
                TenantA,
                TargetTwitchId,
                "cross-channel raid",
                Arg.Any<CancellationToken>()
            );
        await twitch
            .Received(1)
            .BanUserAsync(
                TenantB,
                TargetTwitchId,
                "cross-channel raid",
                Arg.Any<CancellationToken>()
            );
        await twitch
            .Received(1)
            .BanUserAsync(
                TenantC,
                TargetTwitchId,
                "cross-channel raid",
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task AChannelThatDidNotOptIn_IsNeitherPreviewedNorBanned_ByApply()
    {
        Guid notOptedIn = Guid.Parse("0199e000-0000-7000-8000-0000000000e1");
        using (AppDbContext seed = NewDbContext())
        {
            SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
            seed.Channels.Add(
                new Channel
                {
                    Id = notOptedIn,
                    OwnerUserId = Guid.NewGuid(),
                    Provider = AuthEnums.Platform.Twitch,
                    ExternalChannelId = "ext-not-opted-in",
                    Name = "not-opted-in",
                    NameNormalized = "not-opted-in",
                }
            );
            seed.ChannelCommunityStandings.Add(
                new ChannelCommunityStanding
                {
                    BroadcasterId = notOptedIn,
                    UserId = TargetUserId,
                    Standing = CommunityStanding.Everyone,
                }
            );
            seed.SaveChanges();
            seed.Channels.Single(c => c.Id == notOptedIn)
                .AcceptsNetworkBlocks.Should()
                .BeFalse("a channel owner has to turn network blocks on");
        }

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);

        Result<NetworkBlockPreviewDto> preview = await sut.PreviewAsync(
            OperatorId,
            TargetTwitchId,
            Why
        );
        preview.Value.TenantCount.Should().Be(3);
        preview
            .Value.Tenants.Select(t => t.BroadcasterId)
            .Should()
            .BeEquivalentTo([TenantA, TenantB, TenantC]);

        Result<NetworkBlockDto> applied = await sut.ApplyAsync(
            OperatorId,
            new ApplyNetworkBlockRequest(TargetTwitchId, "cross-channel raid", Why, 3)
        );

        applied.IsSuccess.Should().BeTrue(applied.ErrorMessage);
        applied.Value.ChannelCount.Should().Be(3);
        await twitch
            .DidNotReceive()
            .BanUserAsync(
                notOptedIn,
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Apply_WhileABlockIsStillEnforced_IsRefused_AndBansNobodyTwice()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);
        ApplyNetworkBlockRequest request = new(TargetTwitchId, "raid", Why, 3);
        (await sut.ApplyAsync(OperatorId, request)).IsSuccess.Should().BeTrue();

        Result<NetworkBlockDto> repeat = await sut.ApplyAsync(OperatorId, request);

        repeat.ErrorCode.Should().Be("NETWORK_BLOCK_ACTIVE");
        (await db.NetworkBlocks.CountAsync(b => b.TargetUserId == TargetUserId)).Should().Be(1);
        await twitch
            .Received(1)
            .BanUserAsync(
                TenantA,
                TargetTwitchId,
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Apply_WithAStaleConfirmedCount_FailsClosed_AndAppliesNothing()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);

        // The operator saw 3 tenants in an earlier preview; the real count is still 3, but they confirm
        // against a number that no longer matches (2) — the number they never actually saw.
        Result<NetworkBlockDto> result = await sut.ApplyAsync(
            OperatorId,
            new ApplyNetworkBlockRequest(TargetTwitchId, "cross-channel raid", Why, 2)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("PREVIEW_STALE");
        await twitch
            .DidNotReceive()
            .BanUserAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            );
        db.NetworkBlocks.Should().BeEmpty("a stale count must act on nothing, not partially apply");
    }

    // ---- Enforcement reads the network flag, not a per-tenant row --------------------------------------

    [Fact]
    public async Task AfterApply_TheActorIsRefused_InATenantTheyWereNeverIndividuallyBlockedIn()
    {
        Guid untouchedTenant = Guid.Parse("0199e000-0000-7000-8000-0000000000f1");

        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
        seed.Channels.Add(
            new Channel
            {
                Id = untouchedTenant,
                OwnerUserId = Guid.NewGuid(),
                Provider = AuthEnums.Platform.Twitch,
                ExternalChannelId = "ext-untouched",
                Name = "untouched",
                NameNormalized = "untouched",
                AcceptsNetworkBlocks = true,
            }
        );
        seed.SaveChanges();

        using (AppDbContext apply = NewDbContext())
        {
            (NetworkBlockService applySut, _) = NewService(apply);
            Result<NetworkBlockDto> applied = await applySut.ApplyAsync(
                OperatorId,
                new ApplyNetworkBlockRequest(TargetTwitchId, "raid", Why, 3)
            );
            applied.IsSuccess.Should().BeTrue(applied.ErrorMessage);
        }

        // The enforcement gate: HasCapabilityAsync must deny the actor EVERYWHERE, including a tenant
        // that never had a per-tenant row for them at all — proving it reads the network block, not a
        // per-tenant permit/ban table.
        using AppDbContext check = NewDbContext();
        RoleResolver roles = new(
            check,
            TimeProvider.System,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        Result<bool> allowed = await roles.HasCapabilityAsync(
            TargetUserId,
            untouchedTenant,
            "chat:send-command"
        );

        allowed.IsSuccess.Should().BeTrue(allowed.ErrorMessage);
        allowed
            .Value.Should()
            .BeFalse(
                "a network-blocked actor must be refused in every tenant, not only the ones they were seen in"
            );
    }

    [Fact]
    public async Task WithNoNetworkBlock_AnUnrelatedUserIsNotAffected()
    {
        using AppDbContext seed = NewDbContext();
        seed.SaveChanges();

        using AppDbContext check = NewDbContext();
        RoleResolver roles = new(
            check,
            TimeProvider.System,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        Result<int> level = await roles.ResolveEffectiveLevelAsync(TargetUserId, TenantA);

        level.IsSuccess.Should().BeTrue();
    }

    // ---- Lifting reverses the real effect, and stays honest on a partial outcome -----------------------

    [Fact]
    public async Task Lift_UnbansEveryTenantTheApplyTouched_AndFullyLiftsWhenAllSucceed()
    {
        Guid blockId;
        using (AppDbContext seed = NewDbContext())
        {
            SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
            (NetworkBlockService applySut, _) = NewService(seed);
            Result<NetworkBlockDto> applied = await applySut.ApplyAsync(
                OperatorId,
                new ApplyNetworkBlockRequest(TargetTwitchId, "raid", Why, 3)
            );
            applied.IsSuccess.Should().BeTrue(applied.ErrorMessage);
            blockId = applied.Value.Id;
        }

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);

        Result<NetworkBlockDto> lifted = await sut.LiftAsync(
            OperatorId,
            blockId,
            "false positive — cleared by review"
        );

        lifted.IsSuccess.Should().BeTrue(lifted.ErrorMessage);
        lifted.Value.Status.Should().Be(NetworkBlockStatus.Lifted);
        lifted.Value.LiftedAt.Should().NotBeNull();
        lifted.Value.LiftedByPrincipalId.Should().Be(OperatorId);
        lifted.Value.LiftJustification.Should().Be("false positive — cleared by review");
        lifted.Value.RestoredChannelCount.Should().Be(3);
        lifted.Value.LiftFailedChannelIds.Should().BeEmpty();

        await twitch
            .Received(1)
            .UnbanUserAsync(TenantA, TargetTwitchId, Arg.Any<CancellationToken>());
        await twitch
            .Received(1)
            .UnbanUserAsync(TenantB, TargetTwitchId, Arg.Any<CancellationToken>());
        await twitch
            .Received(1)
            .UnbanUserAsync(TenantC, TargetTwitchId, Arg.Any<CancellationToken>());

        // The enforcement gate must actually clear once fully lifted.
        RoleResolver roles = new(
            db,
            TimeProvider.System,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        Result<bool> allowed = await roles.HasCapabilityAsync(
            TargetUserId,
            TenantA,
            "chat:send-command"
        );
        allowed.Value.Should().BeTrue("a fully lifted block must stop being enforced");
    }

    [Fact]
    public async Task Lift_WithAFailingLeg_RecordsTheHonestPartialOutcome_AndNeverClaimsACleanLift()
    {
        Guid blockId;
        using (AppDbContext seed = NewDbContext())
        {
            SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
            (NetworkBlockService applySut, _) = NewService(seed);
            Result<NetworkBlockDto> applied = await applySut.ApplyAsync(
                OperatorId,
                new ApplyNetworkBlockRequest(TargetTwitchId, "raid", Why, 3)
            );
            applied.IsSuccess.Should().BeTrue(applied.ErrorMessage);
            blockId = applied.Value.Id;
        }

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);
        // Tenant B's Twitch unban call fails (e.g. token revoked) — the other two still restore.
        twitch
            .UnbanUserAsync(TenantB, TargetTwitchId, Arg.Any<CancellationToken>())
            .Returns(Result.Failure("token revoked", "TWITCH_ERROR"));

        Result<NetworkBlockDto> lifted = await sut.LiftAsync(
            OperatorId,
            blockId,
            "attempting to clear"
        );

        lifted.IsSuccess.Should().BeTrue(lifted.ErrorMessage);
        lifted
            .Value.Status.Should()
            .Be(
                NetworkBlockStatus.Partial,
                "a partial outcome must never claim a clean lift, nor read as an untouched block"
            );
        lifted.Value.LiftedAt.Should().BeNull();
        lifted
            .Value.LiftedByPrincipalId.Should()
            .Be(OperatorId, "who attempted the lift is recorded even on a partial outcome");
        lifted.Value.LiftJustification.Should().Be("attempting to clear");
        lifted.Value.RestoredChannelCount.Should().Be(2);
        lifted
            .Value.LiftFailedChannelIds.Should()
            .ContainSingle()
            .Which.Should()
            .Be(TenantB.ToString());

        // Still enforced network-wide — the honest partial state, not a silent clean lift.
        RoleResolver roles = new(
            db,
            TimeProvider.System,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        Result<bool> allowed = await roles.HasCapabilityAsync(
            TargetUserId,
            TenantA,
            "chat:send-command"
        );
        allowed
            .Value.Should()
            .BeFalse("a partially-lifted block stays enforced rather than silently clearing");
    }

    [Fact]
    public async Task Lift_Retry_ReattemptsOnlyTheFailedLegs_AndFullyLiftsOnceTheyRestore()
    {
        Guid blockId;
        using (AppDbContext seed = NewDbContext())
        {
            SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
            (NetworkBlockService applySut, ITwitchModerationApi applyTwitch) = NewService(seed);
            Result<NetworkBlockDto> applied = await applySut.ApplyAsync(
                OperatorId,
                new ApplyNetworkBlockRequest(TargetTwitchId, "raid", Why, 3)
            );
            applied.IsSuccess.Should().BeTrue(applied.ErrorMessage);
            blockId = applied.Value.Id;

            // First attempt: Tenant B's token is revoked, the other two restore.
            applyTwitch
                .UnbanUserAsync(TenantB, TargetTwitchId, Arg.Any<CancellationToken>())
                .Returns(Result.Failure("token revoked", "TWITCH_ERROR"));
            (await applySut.LiftAsync(OperatorId, blockId, "first attempt"))
                .Value.Status.Should()
                .Be(NetworkBlockStatus.Partial);
        }

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, ITwitchModerationApi twitch) = NewService(db);

        Result<NetworkBlockDto> lifted = await sut.LiftAsync(OperatorId, blockId, "retry");

        lifted.IsSuccess.Should().BeTrue(lifted.ErrorMessage);
        lifted.Value.Status.Should().Be(NetworkBlockStatus.Lifted);
        lifted.Value.LiftedAt.Should().NotBeNull();
        lifted
            .Value.RestoredChannelCount.Should()
            .Be(3, "the two legs restored on the first attempt still count");
        lifted.Value.LiftFailedChannelIds.Should().BeEmpty();

        // Only the owed leg was re-attempted — the restored ones were never un-banned twice.
        await twitch
            .Received(1)
            .UnbanUserAsync(TenantB, TargetTwitchId, Arg.Any<CancellationToken>());
        await twitch
            .DidNotReceive()
            .UnbanUserAsync(TenantA, TargetTwitchId, Arg.Any<CancellationToken>());
        await twitch
            .DidNotReceive()
            .UnbanUserAsync(TenantC, TargetTwitchId, Arg.Any<CancellationToken>());

        RoleResolver roles = new(
            db,
            TimeProvider.System,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );
        Result<bool> allowed = await roles.HasCapabilityAsync(
            TargetUserId,
            TenantA,
            "chat:send-command"
        );
        allowed.Value.Should().BeTrue("a block lifted on retry must stop being enforced");
    }

    // ---- Authorization: a genuine failure, and a dangerous capability held by a NAMED operator ----------

    [Fact]
    public async Task WithoutThePermission_PreviewIsRefused_AsAGenuineAuthorizationFailure()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OtherPrincipalId); // no permissions at all
        seed.SaveChanges();

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, _) = NewService(db);

        Result<NetworkBlockPreviewDto> preview = await sut.PreviewAsync(
            OtherPrincipalId,
            TargetTwitchId,
            Why
        );

        preview
            .IsFailure.Should()
            .BeTrue(
                "a denial must be a genuine authorization failure, never an empty success result"
            );
        preview.ErrorCode.Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task WithoutAJustification_ApplyIsRefused()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, _) = NewService(db);

        Result<NetworkBlockDto> result = await sut.ApplyAsync(
            OperatorId,
            new ApplyNetworkBlockRequest(TargetTwitchId, "raid", "", 3)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task TheCapability_IsHeldByOneNamedOperator_NotByEveryPrincipalOfABroaderRole()
    {
        using AppDbContext seed = NewDbContext();
        // OperatorId is individually assigned network:block:manage. OtherPrincipalId holds a totally
        // different, broad platform role (trust-safety review) that does NOT carry it — proving the
        // dangerous capability is a per-principal grant, not something a broad role hands out wholesale.
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
        SeedOperator(seed, OtherPrincipalId, IamPermissionKeys.TrustSafetyReview);

        using AppDbContext db = NewDbContext();
        (NetworkBlockService sut, _) = NewService(db);

        Result<NetworkBlockPreviewDto> named = await sut.PreviewAsync(
            OperatorId,
            TargetTwitchId,
            Why
        );
        Result<NetworkBlockPreviewDto> other = await sut.PreviewAsync(
            OtherPrincipalId,
            TargetTwitchId,
            Why
        );

        named.IsSuccess.Should().BeTrue(named.ErrorMessage);
        other
            .IsFailure.Should()
            .BeTrue("holding a different, broad platform role must not carry this capability");
        other.ErrorCode.Should().Be("FORBIDDEN");
    }

    // ---- A block ends every way in at once, and keeps the user out ---------------------------------

    private const string ApiKeySecret = "nnz_at_network-block-test-secret";

    [Fact]
    public async Task Apply_EndsTheUsersSessionAccessTokenAndApiKeys_SoTheNextRequestIsRefused()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);
        seed.AutomationApiTokens.Add(
            new AutomationApiToken
            {
                BroadcasterId = TenantC,
                Name = "stream deck",
                TokenHash = AutomationApiTokenService.HashSecret(ApiKeySecret),
                TokenPrefix = "nnz_at_netw",
                CreatedByUserId = TargetUserId,
            }
        );
        seed.SaveChanges();

        using AppDbContext db = NewDbContext();
        (SessionService sessions, SessionRevocationService revocation) = NewSessions(db);
        Result<SessionTokensDto> live = await sessions.CreateSessionAsync(
            TargetUserId,
            TenantC,
            new(AuthEnums.ClientType.Web, "1.2.3.4", "agent")
        );
        live.IsSuccess.Should().BeTrue(live.ErrorMessage);
        AutomationTokenAuthenticator apiKeys = new(db, TimeProvider.System);
        (await apiKeys.AuthenticateAsync(ApiKeySecret)).IsSuccess.Should().BeTrue();
        (NetworkBlockService sut, _) = NewService(db, sessions);

        Result<NetworkBlockDto> result = await sut.ApplyAsync(
            OperatorId,
            new ApplyNetworkBlockRequest(TargetTwitchId, "cross-channel raid", Why, 3)
        );

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        // The access token carries the session id: a revoked sid is a 401 on this instance at once. Another
        // instance that looked the sid up just before keeps that answer for its 5 second local cache window.
        (await revocation.IsRevokedAsync(live.Value.SessionId))
            .Should()
            .BeTrue();
        Result<AuthSessionDto> session = await sessions.ValidateSessionAsync(live.Value.SessionId);
        session.IsFailure.Should().BeTrue();
        Result<SessionTokensDto> refreshed = await sessions.RotateAsync(
            live.Value.RawRefreshToken,
            new(AuthEnums.ClientType.Web, "1.2.3.4", "agent")
        );
        refreshed.IsFailure.Should().BeTrue();
        Result<AutomationPrincipal> apiKey = await apiKeys.AuthenticateAsync(ApiKeySecret);
        apiKey.ErrorCode.Should().Be("UNAUTHENTICATED");
        AutomationApiToken stored = await db
            .AutomationApiTokens.IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync();
        stored.RevokedAt.Should().Be(Now.UtcDateTime);
    }

    [Fact]
    public async Task ABlockedUser_CannotSignInAgain_UntilTheBlockIsLifted()
    {
        using AppDbContext seed = NewDbContext();
        SeedOperator(seed, OperatorId, IamPermissionKeys.NetworkBlockManage);

        using AppDbContext db = NewDbContext();
        (SessionService sessions, _) = NewSessions(db);
        (NetworkBlockService sut, _) = NewService(db, sessions);
        Result<NetworkBlockDto> block = await sut.ApplyAsync(
            OperatorId,
            new ApplyNetworkBlockRequest(TargetTwitchId, "cross-channel raid", Why, 3)
        );
        block.IsSuccess.Should().BeTrue(block.ErrorMessage);

        Result<SessionTokensDto> refused = await sessions.CreateSessionAsync(
            TargetUserId,
            TenantC,
            new(AuthEnums.ClientType.Web, "1.2.3.4", "agent")
        );

        refused.IsFailure.Should().BeTrue();
        refused.ErrorCode.Should().Be("NETWORK_BLOCKED");
        (await db.AuthSessions.AsNoTracking().AnyAsync(s => s.UserId == TargetUserId))
            .Should()
            .BeFalse();

        await sut.LiftAsync(OperatorId, block.Value.Id, Why);
        Result<SessionTokensDto> afterLift = await sessions.CreateSessionAsync(
            TargetUserId,
            TenantC,
            new(AuthEnums.ClientType.Web, "1.2.3.4", "agent")
        );
        afterLift.IsSuccess.Should().BeTrue(afterLift.ErrorMessage);
    }
}
