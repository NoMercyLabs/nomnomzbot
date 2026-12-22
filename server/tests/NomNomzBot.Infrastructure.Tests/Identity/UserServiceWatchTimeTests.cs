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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Identity;

public sealed class UserServiceWatchTimeTests
{
    [Fact]
    public async Task Channel_appearance_shows_watch_time_for_a_viewer_without_chat_messages()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid userId = Guid.NewGuid();
        Guid channelId = Guid.NewGuid();
        db.Users.Add(
            new User
            {
                Id = userId,
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
                TwitchUserId = "viewer-1",
                BroadcasterType = "viewer",
                Enabled = true,
            }
        );
        db.Channels.Add(
            new Channel
            {
                Id = channelId,
                OwnerUserId = userId,
                TwitchChannelId = "channel-1",
                ExternalChannelId = "channel-1",
                Name = "channel",
                NameNormalized = "channel",
            }
        );
        db.ViewerProfiles.Add(
            new ViewerProfile
            {
                BroadcasterId = channelId,
                ViewerUserId = userId,
                ViewerTwitchUserId = "viewer-1",
                TotalWatchSeconds = 12_000,
            }
        );
        await db.SaveChangesAsync();

        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        ServiceProvider provider = services.BuildServiceProvider();
        IUserService sut = AuthTestBuilder.UserService(
            db,
            currentUser,
            provider.GetRequiredService<IServiceScopeFactory>()
        );

        Result<List<UserChannelAppearanceDto>> result = await sut.GetUserChannelsAsync(
            userId.ToString()
        );

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.WatchTime.Should().Be("3h 20m");
    }

    [Fact]
    public async Task Stats_show_persisted_watch_seconds_as_fractional_hours()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid userId = Guid.NewGuid();
        Guid channelId = Guid.NewGuid();
        db.Users.Add(
            new User
            {
                Id = userId,
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
                TwitchUserId = "viewer-1",
                BroadcasterType = "viewer",
                Enabled = true,
            }
        );
        db.ViewerProfiles.Add(
            new ViewerProfile
            {
                BroadcasterId = channelId,
                ViewerUserId = userId,
                ViewerTwitchUserId = "viewer-1",
                TotalWatchSeconds = 12_000,
            }
        );
        await db.SaveChangesAsync();

        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        ServiceProvider provider = services.BuildServiceProvider();
        IUserService sut = AuthTestBuilder.UserService(
            db,
            currentUser,
            provider.GetRequiredService<IServiceScopeFactory>()
        );

        Result<UserStatsDto> result = await sut.GetStatsAsync(userId.ToString());

        result.IsSuccess.Should().BeTrue();
        result.Value.WatchHours.Should().BeApproximately(3.3333333333333335, 0.000001);
    }

    [Fact]
    public async Task A_timeout_adds_no_message_to_the_count_of_the_timed_out_person()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid userId = Guid.NewGuid();
        Guid channelId = Guid.NewGuid();
        db.Users.Add(
            new User
            {
                Id = userId,
                Username = "viewer",
                UsernameNormalized = "viewer",
                DisplayName = "Viewer",
                TwitchUserId = "viewer-1",
                BroadcasterType = "viewer",
                Enabled = true,
            }
        );
        db.Channels.Add(
            new Channel
            {
                Id = channelId,
                OwnerUserId = userId,
                TwitchChannelId = "channel-1",
                ExternalChannelId = "channel-1",
                Name = "channel",
                NameNormalized = "channel",
            }
        );
        db.ChatMessages.AddRange(
            Line(channelId, "line-1", "message", null),
            Line(channelId, "timeout-1", "moderation", "chat_clear_user")
        );
        await db.SaveChangesAsync();
        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        IUserService sut = AuthTestBuilder.UserService(
            db,
            Substitute.For<ICurrentUserService>(),
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()
        );

        Result<UserStatsDto> stats = await sut.GetStatsAsync(userId.ToString());
        Result<List<UserChannelAppearanceDto>> channels = await sut.GetUserChannelsAsync(
            userId.ToString()
        );

        stats.Value.MessageCount.Should().Be(1);
        channels.Value.Should().ContainSingle().Which.Messages.Should().Be(1);
    }

    private static ChatMessage Line(Guid channelId, string id, string kind, string? noticeType) =>
        new()
        {
            Id = id,
            BroadcasterId = channelId,
            UserId = "viewer-1",
            Username = "viewer",
            DisplayName = "Viewer",
            UserType = "viewer",
            Message = "hi",
            Kind = kind,
            NoticeType = noticeType,
        };
}
