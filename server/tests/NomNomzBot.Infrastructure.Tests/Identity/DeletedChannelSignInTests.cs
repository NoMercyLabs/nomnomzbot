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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Integrations.Services;
using NomNomzBot.Domain.Chat.Interfaces;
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

    [Fact]
    public async Task Signing_in_leaves_the_deleted_channel_deleted_and_announces_no_new_channel()
    {
        AuthDbContext db = AuthTestBuilder.NewContext(Guid.NewGuid().ToString());
        await SeedDeletedChannelAsync(db);
        RecordingEventBus bus = new();

        Result<AuthResultDto> signIn = await AuthServiceReAuthOnboardingRepublishTests
            .Build(db, bus)
            .HandleTwitchCallbackAsync(
                new() { Code = "auth-code" },
                new("web", "127.0.0.1", "test-agent")
            );

        signIn.IsSuccess.Should().BeTrue(signIn.ErrorMessage);
        Channel channel = await db.Channels.IgnoreQueryFilters().AsNoTracking().SingleAsync();
        channel.DeletedAt.Should().Be(DeletedAt);
        channel.Enabled.Should().BeFalse();
        bus.Published.OfType<ChannelOnboardedEvent>().Should().BeEmpty();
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

        Guid? channelId = await new PlatformChannelProvisioner(db).GetOrCreateAsync(
            ownerId,
            AuthEnums.Platform.YouTube,
            "UCyt",
            "yt"
        );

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
        new(
            db,
            new FakeTimeProvider(new(DeletedAt.AddDays(1))),
            new RecordingEventBus(),
            Substitute.For<IChannelRegistry>(),
            Substitute.For<ITwitchEventSubService>(),
            Substitute.For<IChatProvider>(),
            Substitute.For<IBuiltinResponseComposer>(),
            Substitute.For<IBotModeratorStatusService>(),
            new SupportContactService(db, new ConfigurationBuilder().Build()),
            Substitute.For<IDeletedChannelAccessService>()
        );
}
