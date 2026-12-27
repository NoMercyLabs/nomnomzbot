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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Identity.Jobs;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.Platform;

/// <summary>
/// PRODUCT-ALIGNMENT D1: one channel, many platforms, shared config. A YouTube or Kick presence row
/// answers chat with the streamer's own commands and settings, which live on the main channel.
/// </summary>
public sealed class ChannelRegistryConfigOwnerTests
{
    private static readonly Guid Owner = Guid.Parse("0199c000-0000-7000-8000-0000000000a1");
    private static readonly Guid Main = Guid.Parse("0199c000-0000-7000-8000-0000000000b1");
    private static readonly Guid YouTube = Guid.Parse("0199c000-0000-7000-8000-0000000000b2");

    [Fact]
    public async Task A_youtube_presence_answers_with_the_main_channels_commands_and_prefix()
    {
        (ChannelRegistry registry, AuthDbContext db) = await BuildAsync();

        ChannelContext ctx = await registry.GetOrCreateAsync(YouTube, "UCstreamer", "Streamer YT");

        ctx.BroadcasterId.Should().Be(YouTube, "chat and replies still route to the YouTube row");
        ctx.ConfigBroadcasterId.Should().Be(Main);
        ctx.Commands.Keys.Should().Contain("hello");
        ctx.CommandPrefix.Should().Be("?");
    }

    [Fact]
    public async Task Editing_a_main_channel_command_refreshes_its_youtube_presence()
    {
        (ChannelRegistry registry, AuthDbContext db) = await BuildAsync();
        ChannelContext ctx = await registry.GetOrCreateAsync(YouTube, "UCstreamer", "Streamer YT");

        db.Commands.Add(
            new()
            {
                BroadcasterId = Main,
                Name = "bye",
                NameNormalized = "bye",
                TemplateResponse = "see you",
            }
        );
        await db.SaveChangesAsync();
        await registry.InvalidateCommandsAsync(Main);

        ctx.Commands.Keys.Should().Contain("bye");
    }

    [Fact]
    public async Task A_youtube_presence_speaks_the_main_channels_names_and_follows_a_rename()
    {
        (ChannelRegistry registry, AuthDbContext db) = await BuildAsync();
        ChannelContext ctx = await registry.GetOrCreateAsync(YouTube, "UCstreamer", "Streamer YT");
        ctx.DisplayName.Should().Be("Streamer");
        ctx.Main.Should().Be(new MainChannelIdentity("streamer", "tw123"));

        User owner = await db.Users.SingleAsync();
        owner.Username = "new_name";
        owner.DisplayName = "New_Name";
        await db.SaveChangesAsync();
        await ChannelRenameFollower.FollowAsync(db, registry, new RecordingEventBus(), default);

        ctx.DisplayName.Should().Be("New_Name");
        ctx.Main.Should().Be(new MainChannelIdentity("new_name", "tw123"));
    }

    [Fact]
    public async Task A_main_channel_keeps_its_own_config()
    {
        (ChannelRegistry registry, _) = await BuildAsync();

        ChannelContext ctx = await registry.GetOrCreateAsync(Main, "tw123", "streamer");

        ctx.ConfigBroadcasterId.Should().Be(Main);
        ctx.Commands.Keys.Should().Contain("hello");
    }

    private static async Task<(ChannelRegistry, AuthDbContext)> BuildAsync()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Users.Add(
            new()
            {
                Id = Owner,
                TwitchUserId = "tw123",
                Username = "streamer",
                UsernameNormalized = "streamer",
                DisplayName = "Streamer",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = Main,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.Twitch,
                TwitchChannelId = "tw123",
                ExternalChannelId = "tw123",
                Name = "streamer",
                NameNormalized = "streamer",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
                CommandPrefix = "?",
            }
        );
        db.Channels.Add(
            new()
            {
                Id = YouTube,
                OwnerUserId = Owner,
                Provider = AuthEnums.Platform.YouTube,
                ExternalChannelId = "UCstreamer",
                Name = "Streamer YT",
                NameNormalized = "streamer yt",
                IsOnboarded = true,
                DeploymentMode = AuthEnums.DeploymentMode.Saas,
                BillingTierKey = "free",
            }
        );
        db.Commands.Add(
            new()
            {
                BroadcasterId = Main,
                Name = "hello",
                NameNormalized = "hello",
                TemplateResponse = "hi there",
            }
        );
        await db.SaveChangesAsync();

        ServiceCollection services = new();
        services.AddSingleton<IApplicationDbContext>(db);
        ServiceProvider provider = services.BuildServiceProvider();
        ChannelRegistry registry = new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ChannelRegistry>.Instance,
            new FakeTimeProvider(DateTimeOffset.UtcNow)
        );
        return (registry, db);
    }
}
