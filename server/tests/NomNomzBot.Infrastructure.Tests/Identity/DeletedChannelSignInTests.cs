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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Configuration;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// A deleted channel comes back only through its own restore. Signing in, opening it as a moderator or meeting
/// it on another platform neither revives it nor makes a second channel for the same account.
/// </summary>
public sealed class DeletedChannelSignInTests
{
    // The Twitch identity AuthServiceReAuthOnboardingRepublishTests.Build signs in as.
    private const string OwnerTwitchId = "tw-100";
    private static readonly DateTime DeletedAt = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    // 30 days after the delete: from this moment on a restore is refused.
    private static readonly DateTime WindowEnd = new(2027, 1, 19, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Signing_in_leaves_the_deleted_channel_deleted_and_announces_no_new_channel()
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        await SeedDeletedChannelAsync(db);
        RecordingEventBus bus = new();
        IIntegrationTokenVault vault = AuthServiceReAuthOnboardingRepublishTests.NewVault();

        Result<AuthResultDto> signIn = await AuthServiceReAuthOnboardingRepublishTests
            .Build(db, bus, vault)
            .HandleTwitchCallbackAsync(
                new() { Code = "auth-code" },
                new("web", "127.0.0.1", "test-agent")
            );

        signIn.IsSuccess.Should().BeTrue(signIn.ErrorMessage);
        Channel channel = await db.Channels.IgnoreQueryFilters().AsNoTracking().SingleAsync();
        channel.DeletedAt.Should().Be(DeletedAt);
        channel.Enabled.Should().BeFalse();
        bus.Published.OfType<ChannelOnboardedEvent>().Should().BeEmpty();
        UpsertConnectionDto kept = vault
            .ReceivedCalls()
            .SelectMany(call => call.GetArguments())
            .OfType<UpsertConnectionDto>()
            .Should()
            .ContainSingle()
            .Subject;
        kept.BroadcasterId.Should().BeNull("a deleted channel holds no access");
        kept.ProviderAccountId.Should().Be(OwnerTwitchId);
    }

    [Fact]
    public async Task Onboarding_again_is_refused_and_makes_no_second_channel()
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        Channel deleted = await SeedDeletedChannelAsync(db);

        Result<ChannelDto> onboarded = await BuildChannelService(db)
            .OnboardAsync(deleted.OwnerUserId.ToString(), new() { BroadcasterId = OwnerTwitchId });

        onboarded.IsFailure.Should().BeTrue();
        (await db.Channels.IgnoreQueryFilters().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Onboarding_again_points_to_the_restore_until_the_last_moment_of_the_window()
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        Channel deleted = await SeedDeletedChannelAsync(db);

        Result<ChannelDto> onboarded = await BuildChannelService(db, WindowEnd.AddTicks(-1))
            .OnboardAsync(deleted.OwnerUserId.ToString(), new() { BroadcasterId = OwnerTwitchId });

        onboarded.ErrorCode.Should().Be("CHANNEL_DELETED");
        (await db.Channels.IgnoreQueryFilters().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Onboarding_again_after_the_window_makes_a_fresh_channel()
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        Channel deleted = await SeedDeletedChannelAsync(db);

        Result<ChannelDto> onboarded = await BuildChannelService(db, WindowEnd)
            .OnboardAsync(deleted.OwnerUserId.ToString(), new() { BroadcasterId = OwnerTwitchId });

        onboarded.IsSuccess.Should().BeTrue(onboarded.ErrorMessage);
        await AssertFreshChannelAsync(db, deleted.Id);
    }

    [Theory]
    [InlineData(AuthEnums.Platform.YouTube)]
    [InlineData(AuthEnums.Platform.Kick)]
    public async Task Onboarding_without_a_twitch_account_leaves_an_expired_platform_channel_alone(
        string platform
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        Channel expired = await SeedDeletedChannelAsync(db);
        expired.Provider = platform;
        expired.TwitchChannelId = null;
        expired.ExternalChannelId = "platform-account";
        User owner = await db.Users.SingleAsync();
        owner.TwitchUserId = null;
        await db.SaveChangesAsync();
        string ownerId = owner.Id.ToString();

        Result<ChannelDto>? onboarded = null;
        Exception? crash = await Record.ExceptionAsync(async () =>
            onboarded = await BuildChannelService(db, WindowEnd)
                .OnboardAsync(ownerId, new() { BroadcasterId = ownerId })
        );

        Channel channel = await db.Channels.IgnoreQueryFilters().AsNoTracking().SingleAsync();
        channel.ExternalChannelId.Should().Be("platform-account");
        crash.Should().BeNull();
        onboarded!.ErrorCode.Should().Be("VALIDATION_FAILED");
    }

    [Fact]
    public async Task Signing_in_after_the_window_makes_a_fresh_channel()
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        Channel deleted = await SeedDeletedChannelAsync(db);
        // The sign-in helper runs on the real clock.
        deleted.DeletedAt = DateTime.UtcNow.AddDays(-31);
        await db.SaveChangesAsync();

        Result<AuthResultDto> signIn = await AuthServiceReAuthOnboardingRepublishTests
            .Build(
                db,
                new RecordingEventBus(),
                AuthServiceReAuthOnboardingRepublishTests.NewVault()
            )
            .HandleTwitchCallbackAsync(
                new() { Code = "auth-code" },
                new("web", "127.0.0.1", "test-agent")
            );

        signIn.IsSuccess.Should().BeTrue(signIn.ErrorMessage);
        await AssertFreshChannelAsync(db, deleted.Id);
    }

    // BotChoice null is what opens the guide that asks who speaks in chat.
    private static async Task AssertFreshChannelAsync(AuthDbContext db, Guid deletedId)
    {
        List<Channel> channels = await db
            .Channels.IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync();
        Channel fresh = channels.Single(channel => channel.TwitchChannelId == OwnerTwitchId);
        fresh.Id.Should().NotBe(deletedId);
        fresh.DeletedAt.Should().BeNull();
        fresh.BotChoice.Should().BeNull();
        fresh.IsOnboarded.Should().BeTrue();
        channels.Single(channel => channel.Id == deletedId).DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task A_moderator_cannot_open_a_deleted_channel()
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        Channel deleted = await SeedDeletedChannelAsync(db);

        Result<Guid> opened = await BuildChannelService(db)
            .EnsureModeratedTenantAsync(OwnerTwitchId, "stoney", "Stoney", deleted.OwnerUserId);

        opened.IsFailure.Should().BeTrue();
        (await db.Channels.IgnoreQueryFilters().CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task A_deleted_platform_channel_is_not_made_again()
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        Guid ownerId = Guid.CreateVersion7();
        db.Channels.Add(
            new()
            {
                OwnerUserId = ownerId,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "UCyt",
                Name = "yt",
                NameNormalized = "yt",
                DeletedAt = DeletedAt,
            }
        );
        await db.SaveChangesAsync();

        Guid? channelId = await new PlatformChannelProvisioner(
            db,
            new(DeploymentMode.Saas),
            TimeProvider.System
        ).GetOrCreateAsync(ownerId, AuthEnums.Platform.YouTube, "UCyt", "yt");

        channelId.Should().BeNull();
        (await db.Channels.IgnoreQueryFilters().CountAsync()).Should().Be(1);
    }

    private static async Task<Channel> SeedDeletedChannelAsync(AuthDbContext db)
    {
        User owner = new()
        {
            TwitchUserId = OwnerTwitchId,
            Username = "stoney",
            UsernameNormalized = "stoney",
            DisplayName = "Stoney",
        };
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        Channel channel = new()
        {
            OwnerUserId = owner.Id,
            TwitchChannelId = OwnerTwitchId,
            ExternalChannelId = OwnerTwitchId,
            Name = "stoney",
            NameNormalized = "stoney",
            IsOnboarded = true,
            Enabled = false,
            DeletedAt = DeletedAt,
        };
        db.Channels.Add(channel);
        await db.SaveChangesAsync();
        return channel;
    }

    private static ChannelService BuildChannelService(AuthDbContext db) =>
        BuildChannelService(db, DeletedAt.AddDays(1));

    internal static ChannelService BuildChannelService(IApplicationDbContext db, DateTime now) =>
        new(
            db,
            new FakeTimeProvider(new(now)),
            new RecordingEventBus(),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<ITwitchEventSubService>(),
            Substitute.For<IChatProvider>(),
            Substitute.For<IBuiltinResponseComposer>(),
            Substitute.For<IBotModeratorStatusService>(),
            new SupportContactService(db, new ConfigurationBuilder().Build()),
            Substitute.For<IDeletedChannelAccessService>(),
            Substitute.For<IDeletedChannelPlanService>(),
            new(DeploymentMode.Saas)
        );
}
