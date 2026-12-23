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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Identity.Jobs;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Rewards.EventHandlers;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// One streamer has one channel row per platform. The real schema accepts them, the Twitch channel stays the
/// streamer's own channel everywhere one is picked, and Twitch-only work leaves the other rows alone.
/// </summary>
public sealed class OneOwnerManyPlatformChannelsTests
{
    // The Twitch identity AuthServiceReAuthOnboardingRepublishTests.Build signs in as.
    private const string OwnerTwitchId = "tw-100";

    private static readonly DateTime Older = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Newer = new(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task The_real_schema_holds_a_twitch_a_youtube_and_a_kick_channel_for_one_owner()
    {
        await using SqliteConnection connection = new("DataSource=:memory:");
        await connection.OpenAsync();
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(connection)
            .Options;
        await using AppDbContext db = new(options);
        await db.Database.EnsureCreatedAsync();
        User owner = NewOwner();
        db.Users.Add(owner);
        db.Channels.Add(NewChannel(owner.Id, AuthEnums.Platform.Twitch, OwnerTwitchId, Older));
        await db.SaveChangesAsync();

        PlatformChannelProvisioner provisioner = new(db);
        Guid youTube = await provisioner.GetOrCreateAsync(
            owner.Id,
            AuthEnums.Platform.YouTube,
            "UCstoney",
            "Stoney"
        );
        Guid kick = await provisioner.GetOrCreateAsync(
            owner.Id,
            AuthEnums.Platform.Kick,
            "4242",
            "Stoney"
        );
        Guid youTubeAgain = await provisioner.GetOrCreateAsync(
            owner.Id,
            AuthEnums.Platform.YouTube,
            "UCstoney",
            "Stoney"
        );

        youTubeAgain.Should().Be(youTube, "the same platform account keeps its row");
        List<Channel> channels = await db
            .Channels.AsNoTracking()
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

    [Fact]
    public async Task Twitch_sign_in_creates_the_twitch_channel_beside_an_existing_youtube_one()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        User owner = NewOwner();
        Channel youTube = NewChannel(owner.Id, AuthEnums.Platform.YouTube, "UCstoney", Older);
        db.Users.Add(owner);
        db.Channels.Add(youTube);
        await db.SaveChangesAsync();
        RecordingEventBus bus = new();

        Result<AuthResultDto> signIn = await AuthServiceReAuthOnboardingRepublishTests
            .Build(db, bus)
            .HandleTwitchCallbackAsync(
                new() { Code = "auth-code" },
                new AuthContextDto("web", "127.0.0.1", "test-agent")
            );

        signIn.IsSuccess.Should().BeTrue(signIn.ErrorMessage);
        Channel twitch = await db
            .Channels.AsNoTracking()
            .SingleAsync(c => c.Provider == AuthEnums.Platform.Twitch);
        twitch.OwnerUserId.Should().Be(owner.Id);
        twitch.TwitchChannelId.Should().Be(OwnerTwitchId);
        bus.Published.OfType<ChannelOnboardedEvent>()
            .Should()
            .ContainSingle()
            .Which.BroadcasterId.Should()
            .Be(twitch.Id);
    }

    [Fact]
    public async Task The_own_channel_is_the_twitch_one_even_when_the_youtube_row_is_older()
    {
        (AuthDbContext db, User owner, Channel twitch, _) = await SeedTwoPlatformsAsync();

        Guid own = await new ChannelAccessService(db).ResolveOwnChannelAsync(owner.Id.ToString());

        own.Should().Be(twitch.Id);
    }

    [Fact]
    public async Task The_channel_list_opens_on_the_twitch_channel()
    {
        (AuthDbContext db, User owner, Channel twitch, Channel youTube) =
            await SeedTwoPlatformsAsync();

        Result<PagedList<ChannelSummaryDto>> list = await BuildChannelService(db)
            .GetChannelsAsync(owner.Id.ToString(), new PaginationParams(1, 25));

        list.IsSuccess.Should().BeTrue(list.ErrorMessage);
        list.Value.Items.Select(c => c.Id)
            .Should()
            .Equal(twitch.Id.ToString(), youTube.Id.ToString());
    }

    [Fact]
    public async Task Onboarding_works_on_the_twitch_channel()
    {
        (AuthDbContext db, User owner, Channel twitch, _) = await SeedTwoPlatformsAsync();

        Result<ChannelDto> onboarded = await BuildChannelService(db)
            .OnboardAsync(owner.Id.ToString(), new() { BroadcasterId = owner.Id.ToString() });

        onboarded.IsSuccess.Should().BeTrue(onboarded.ErrorMessage);
        onboarded.Value.Id.Should().Be(twitch.Id.ToString());
    }

    [Fact]
    public async Task The_twitch_list_jobs_read_the_twitch_channel_only()
    {
        (AuthDbContext db, _, Channel twitch, _) = await SeedTwoPlatformsAsync();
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
            .AddSingleton<IApplicationDbContext>(db)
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

        standingReads.Should().Equal(twitch.Id);
        roleReads.Should().Equal(twitch.Id);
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

    /// <summary>An owner whose YouTube row is older and sorts first by name, so only the platform can pick Twitch.</summary>
    private static async Task<(
        AuthDbContext Db,
        User Owner,
        Channel Twitch,
        Channel YouTube
    )> SeedTwoPlatformsAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        User owner = NewOwner();
        Channel youTube = NewChannel(owner.Id, AuthEnums.Platform.YouTube, "UCstoney", Older);
        youTube.Name = "a-stoney";
        db.Users.Add(owner);
        db.Channels.Add(youTube);
        await db.SaveChangesAsync();
        Channel twitch = NewChannel(owner.Id, AuthEnums.Platform.Twitch, OwnerTwitchId, Newer);
        db.Channels.Add(twitch);
        await db.SaveChangesAsync();
        return (db, owner, twitch, youTube);
    }

    private static User NewOwner() =>
        new()
        {
            TwitchUserId = OwnerTwitchId,
            Username = "stoney",
            UsernameNormalized = "stoney",
            DisplayName = "Stoney",
        };

    private static Channel NewChannel(
        Guid ownerId,
        string provider,
        string externalId,
        DateTime createdAt
    ) =>
        new()
        {
            OwnerUserId = ownerId,
            Provider = provider,
            ExternalChannelId = externalId,
            TwitchChannelId = provider == AuthEnums.Platform.Twitch ? externalId : null,
            Name = "stoney",
            NameNormalized = "stoney",
            Enabled = true,
            IsOnboarded = true,
            CreatedAt = createdAt,
        };

    private static ChannelService BuildChannelService(AuthDbContext db) =>
        new(
            db,
            TimeProvider.System,
            new RecordingEventBus(),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<ITwitchEventSubService>(),
            Substitute.For<IChatProvider>(),
            Substitute.For<IBuiltinResponseComposer>(),
            Substitute.For<IBotModeratorStatusService>(),
            Substitute.For<Application.Platform.Services.ISupportContactService>()
        );
}
