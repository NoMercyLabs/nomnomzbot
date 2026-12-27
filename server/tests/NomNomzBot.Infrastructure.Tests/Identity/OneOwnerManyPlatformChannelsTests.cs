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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.JsonWebTokens;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Identity.Jobs;
using NomNomzBot.Infrastructure.Platform.Auth;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;
using NomNomzBot.Infrastructure.Tests.Platform.Persistence;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// One streamer has one channel row per platform. The real schema of both stores accepts them, the Twitch
/// channel stays the streamer's own channel everywhere one is picked, Twitch-only work leaves the other rows
/// alone, and two streamers who each hold several channels never get each other's.
/// </summary>
public sealed class OneOwnerManyPlatformChannelsTests
{
    // The Twitch identity AuthServiceReAuthOnboardingRepublishTests.Build signs in as.
    private const string OwnerTwitchId = "tw-100";
    private const int BroadcasterLevel = 40;

    private static readonly DateTime Older = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Newer = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly OAuthCallbackDto Callback = new() { Code = "auth-code" };
    private static readonly AuthContextDto Context = new("web", "127.0.0.1", "test-agent");

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task The_real_schema_holds_a_twitch_a_youtube_and_a_kick_channel_for_one_owner(
        string provider
    )
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        User owner = NewOwner("stoney", OwnerTwitchId);
        store.Db.Users.Add(owner);
        store.Db.Channels.Add(NewChannel(owner, AuthEnums.Platform.Twitch, OwnerTwitchId, Older));
        await store.Db.SaveChangesAsync();

        PlatformChannelProvisioner provisioner = new(
            store.Db,
            new(DeploymentMode.Saas),
            TimeProvider.System
        );
        Guid? youTube = await provisioner.GetOrCreateAsync(
            owner.Id,
            AuthEnums.Platform.YouTube,
            "UCstoney",
            "Stoney"
        );
        Guid? kick = await provisioner.GetOrCreateAsync(
            owner.Id,
            AuthEnums.Platform.Kick,
            "4242",
            "Stoney"
        );
        Guid? youTubeAgain = await provisioner.GetOrCreateAsync(
            owner.Id,
            AuthEnums.Platform.YouTube,
            "UCstoney",
            "Stoney"
        );

        youTubeAgain.Should().Be(youTube, "the same platform account keeps its row");
        List<Channel> channels = await store
            .Db.Channels.AsNoTracking()
            .Where(c => c.OwnerUserId == owner.Id)
            .ToListAsync();
        channels
            .Select(c => c.Provider)
            .Should()
            .BeEquivalentTo(
                AuthEnums.Platform.Twitch,
                AuthEnums.Platform.YouTube,
                AuthEnums.Platform.Kick
            );
        channels
            .Single(c => c.Id == kick)
            .TwitchChannelId.Should()
            .BeNull("a Kick channel has no Twitch id");
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Switching_the_youtube_account_adds_a_second_youtube_channel(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        Streamer owner = await SeedStreamerAsync(store, "stoney", OwnerTwitchId);

        Guid? switched = await new PlatformChannelProvisioner(
            store.Db,
            new(DeploymentMode.Saas),
            TimeProvider.System
        ).GetOrCreateAsync(owner.User.Id, AuthEnums.Platform.YouTube, "UCother", "Other");

        switched.Should().NotBe(owner.YouTube.Id);
        (await store.Db.Channels.CountAsync(c => c.Provider == AuthEnums.Platform.YouTube))
            .Should()
            .Be(2);
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task One_platform_account_still_cannot_have_two_channels(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        Streamer owner = await SeedStreamerAsync(store, "stoney", OwnerTwitchId);
        User stranger = NewOwner("stranger", "tw-300");
        store.Db.Users.Add(stranger);
        await store.Db.SaveChangesAsync();
        store.Db.Channels.Add(
            NewChannel(stranger, AuthEnums.Platform.YouTube, owner.YouTube.ExternalChannelId, Newer)
        );

        Func<Task> save = () => store.Db.SaveChangesAsync();

        await save.Should().ThrowAsync<DbUpdateException>();
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Twitch_sign_in_creates_the_twitch_channel_beside_an_existing_youtube_one(
        string provider
    )
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        User owner = NewOwner("stoney", OwnerTwitchId);
        store.Db.Users.Add(owner);
        store.Db.Channels.Add(NewChannel(owner, AuthEnums.Platform.YouTube, "UCstoney", Older));
        await store.Db.SaveChangesAsync();
        RecordingEventBus bus = new();

        Result<AuthResultDto> signIn = await AuthServiceReAuthOnboardingRepublishTests
            .Build(store.Db, bus)
            .HandleTwitchCallbackAsync(Callback, Context);

        signIn.IsSuccess.Should().BeTrue(signIn.ErrorMessage);
        Channel twitch = await store
            .Db.Channels.AsNoTracking()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.Twitch);
        twitch.OwnerUserId.Should().Be(owner.Id);
        twitch.TwitchChannelId.Should().Be(OwnerTwitchId);
        bus.Published.OfType<ChannelOnboardedEvent>()
            .Should()
            .ContainSingle()
            .Which.BroadcasterId.Should()
            .Be(twitch.Id);
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Sign_in_opens_the_owners_own_twitch_channel_and_adds_none(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        await SeedStreamerAsync(store, "other", "tw-200");
        Streamer owner = await SeedStreamerAsync(store, "stoney", OwnerTwitchId);
        ISessionService sessions = Substitute.For<ISessionService>();
        List<(Guid UserId, Guid? ChannelId)> opened = [];
        sessions
            .CreateSessionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid?>(),
                Arg.Any<AuthContextDto>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
            {
                opened.Add((call.ArgAt<Guid>(0), call.ArgAt<Guid?>(1)));
                return Result.Success(
                    new SessionTokensDto("jwt", "refresh", Newer, Newer, Guid.NewGuid())
                );
            });

        Result<AuthResultDto> signIn = await AuthServiceReAuthOnboardingRepublishTests
            .Build(store.Db, new RecordingEventBus(), sessionsOverride: sessions)
            .HandleTwitchCallbackAsync(Callback, Context);

        signIn.IsSuccess.Should().BeTrue(signIn.ErrorMessage);
        opened.Should().Equal((owner.User.Id, owner.Twitch.Id));
        (await store.Db.Channels.CountAsync()).Should().Be(4);
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task The_own_channel_is_the_twitch_one_even_when_the_youtube_row_is_older(
        string provider
    )
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        foreach (Streamer streamer in await SeedTwoStreamersAsync(store))
        {
            Guid own = await new ChannelAccessService(store.Db).ResolveOwnChannelAsync(
                streamer.User.Id.ToString()
            );

            own.Should().Be(streamer.Twitch.Id);
        }
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task The_channel_list_opens_on_the_twitch_channel_and_holds_all_of_that_owner_only(
        string provider
    )
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        foreach (Streamer streamer in await SeedTwoStreamersAsync(store))
        {
            Result<PagedList<ChannelSummaryDto>> list = await BuildChannelService(store.Db)
                .GetChannelsAsync(streamer.User.Id.ToString(), new PaginationParams());

            list.IsSuccess.Should().BeTrue(list.ErrorMessage);
            list.Value.Items.Select(c => Guid.Parse(c.Id))
                .Should()
                .Equal(streamer.Twitch.Id, streamer.YouTube.Id);
        }
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task An_owner_is_broadcaster_on_all_their_channels_and_nobody_on_the_others(
        string provider
    )
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        Streamer[] streamers = await SeedTwoStreamersAsync(store);
        RoleResolver roles = new(
            store.Db,
            TimeProvider.System,
            Substitute.For<IActAsMembershipOverlay>(),
            Substitute.For<IViewAsScope>()
        );

        foreach (Streamer caller in streamers)
        foreach (Streamer owner in streamers)
        foreach (Channel channel in new[] { owner.Twitch, owner.YouTube })
            (await roles.ResolveEffectiveLevelAsync(caller.User.Id, channel.Id))
                .Value.Should()
                .Be(caller == owner ? BroadcasterLevel : 0);
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Acting_as_an_owner_opens_that_owners_twitch_channel(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        IamRoleAssignment grant = new()
        {
            PrincipalId = Guid.NewGuid(),
            ExpiresAt = DateTime.UtcNow.AddHours(1),
        };

        foreach (Streamer streamer in await SeedTwoStreamersAsync(store))
        {
            ImpersonationTokenDto minted = await ImpersonationTokenMinter.MintAsync(
                store.Db,
                PlatformAdminServiceTests.Jwt(),
                grant,
                streamer.User,
                CancellationToken.None
            );

            JsonWebToken token = new JsonWebTokenHandler().ReadJsonWebToken(minted.AccessToken);
            token
                .GetClaim(ClaimTypes.NameIdentifier)
                .Value.Should()
                .Be(streamer.User.Id.ToString());
            token
                .GetClaim(JwtTokenService.TenantClaim)
                .Value.Should()
                .Be(streamer.Twitch.Id.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task Onboarding_works_on_the_twitch_channel(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        Streamer owner = await SeedStreamerAsync(store, "stoney", OwnerTwitchId);
        string userId = owner.User.Id.ToString();

        Result<ChannelDto> onboarded = await BuildChannelService(store.Db)
            .OnboardAsync(userId, new() { BroadcasterId = userId });

        onboarded.IsSuccess.Should().BeTrue(onboarded.ErrorMessage);
        onboarded.Value.Id.Should().Be(owner.Twitch.Id.ToString());
    }

    [Theory]
    [MemberData(nameof(RealSchemaStore.Providers), MemberType = typeof(RealSchemaStore))]
    public async Task The_twitch_list_jobs_read_the_twitch_channel_only(string provider)
    {
        await using RealSchemaStore store = await RealSchemaStore.OpenAsync(provider);
        Streamer owner = await SeedStreamerAsync(store, "stoney", OwnerTwitchId);
        List<Guid> standingReads = [];
        List<Guid> roleReads = [];
        ITwitchStandingSnapshotBuilder standings = Substitute.For<ITwitchStandingSnapshotBuilder>();
        standings
            .BuildAsync(Arg.Do<Guid>(standingReads.Add), Arg.Any<CancellationToken>())
            .Returns<CommunityStandingSnapshot>(_ => throw new InvalidOperationException("stop"));
        ITwitchManagementSnapshotBuilder roles = Substitute.For<ITwitchManagementSnapshotBuilder>();
        roles
            .BuildAsync(Arg.Do<Guid>(roleReads.Add), Arg.Any<CancellationToken>())
            .Returns<ManagementSnapshot>(_ => throw new InvalidOperationException("stop"));
        IServiceScopeFactory scopes = new ServiceCollection()
            .AddSingleton<IApplicationDbContext>(store.Db)
            .AddSingleton(standings)
            .AddSingleton(roles)
            .AddSingleton(Substitute.For<ICommunityStandingService>())
            .AddSingleton(Substitute.For<IMembershipService>())
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>();

        await new CommunityStandingReconcileService(
            scopes,
            NullLogger<CommunityStandingReconcileService>.Instance
        ).TickAsync(CancellationToken.None);
        await new ManagementRoleReconcileService(
            scopes,
            NullLogger<ManagementRoleReconcileService>.Instance
        ).TickAsync(CancellationToken.None);

        standingReads.Should().Equal(owner.Twitch.Id);
        roleReads.Should().Equal(owner.Twitch.Id);
    }

    [Fact]
    public async Task A_twitch_seed_leaves_a_channel_without_a_twitch_id_alone()
    {
        IRewardService rewards = Substitute.For<IRewardService>();
        RewardSeedOnOnboardingHandler handler = new(
            rewards,
            NullLogger<RewardSeedOnOnboardingHandler>.Instance
        );

        await handler.HandleAsync(
            new()
            {
                BroadcasterId = Guid.NewGuid(),
                OwnerUserId = Guid.NewGuid(),
                TwitchChannelId = "",
                Name = "stoney",
            }
        );

        rewards.ReceivedCalls().Should().BeEmpty();
    }

    // ─── scaffolding ───────────────────────────────────────────────────────────

    private sealed record Streamer(User User, Channel Twitch, Channel YouTube);

    private static async Task<Streamer[]> SeedTwoStreamersAsync(RealSchemaStore store) =>
        [
            await SeedStreamerAsync(store, "stoney", OwnerTwitchId),
            await SeedStreamerAsync(store, "other", "tw-200"),
        ];

    /// <summary>An owner whose YouTube row is older and sorts first by name, so only the platform can pick Twitch.</summary>
    private static async Task<Streamer> SeedStreamerAsync(
        RealSchemaStore store,
        string login,
        string twitchId
    )
    {
        User owner = NewOwner(login, twitchId);
        Channel youTube = NewChannel(owner, AuthEnums.Platform.YouTube, $"UC{login}", Older);
        youTube.Name = $"a-{login}";
        store.Db.Users.Add(owner);
        store.Db.Channels.Add(youTube);
        await store.Db.SaveChangesAsync();
        Channel twitch = NewChannel(owner, AuthEnums.Platform.Twitch, twitchId, Newer);
        store.Db.Channels.Add(twitch);
        await store.Db.SaveChangesAsync();
        return new(owner, twitch, youTube);
    }

    internal static User NewOwner(string login, string twitchId) =>
        new()
        {
            Id = Guid.NewGuid(),
            TwitchUserId = twitchId,
            Username = login,
            UsernameNormalized = login,
            DisplayName = login,
        };

    internal static Channel NewChannel(
        User owner,
        string provider,
        string externalId,
        DateTime createdAt
    ) =>
        new()
        {
            OwnerUserId = owner.Id,
            Provider = provider,
            ExternalChannelId = externalId,
            TwitchChannelId = provider == AuthEnums.Platform.Twitch ? externalId : null,
            Name = owner.Username,
            NameNormalized = owner.Username,
            Enabled = true,
            IsOnboarded = true,
            CreatedAt = createdAt,
        };

    internal static ChannelService BuildChannelService(
        IApplicationDbContext db,
        TimeProvider? clock = null
    ) =>
        new(
            db,
            clock ?? TimeProvider.System,
            new RecordingEventBus(),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<ITwitchEventSubService>(),
            Substitute.For<IChatProvider>(),
            Substitute.For<IBuiltinResponseComposer>(),
            Substitute.For<IBotModeratorStatusService>(),
            Substitute.For<Application.Platform.Services.ISupportContactService>(),
            Substitute.For<Application.Integrations.Services.IDeletedChannelAccessService>(),
            Substitute.For<Application.Contracts.Billing.IDeletedChannelPlanService>(),
            new(DeploymentMode.Saas)
        );
}
