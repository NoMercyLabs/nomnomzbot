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
using NomNomzBot.Application.Notifications.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Tests.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Tests.Notifications;

/// <summary>
/// A ban and a sign-out are two states with two different steps: each is one inbox entry, however many topics
/// Twitch revoked, and each goes away by itself when its own state ends.
/// </summary>
public sealed class BotBannedInboxTests
{
    private static readonly Guid ChannelId = Guid.Parse("0192b000-0000-7000-8000-0000000000c1");
    private static readonly DateTime T0 = new(2026, 12, 24, 1, 0, 0, DateTimeKind.Utc);
    private const string BotTwitchId = "900";
    private const string BotLogin = "my_channel_bot";

    [Fact]
    public async Task Eight_revoked_topics_are_one_ban_entry_that_names_the_real_bot()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            AuthEnums.IntegrationStatus.Connected
        );
        await RevokedBotSeed.BanAsync(db, ChannelId, BotTwitchId, T0);

        ActionRequiredItemDto item = (await ItemsAsync(db)).Should().ContainSingle().Subject;

        item.Kind.Should().Be("bot_banned");
        item.Severity.Should().Be("critical");
        item.TitleKey.Should().Be("attention_bot_banned_title");
        item.MessageKey.Should().Be("attention_bot_banned_message");
        item.Parameters.Should().Contain("botName", BotLogin);
    }

    [Fact]
    public async Task A_ban_and_a_sign_out_show_as_two_entries()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            AuthEnums.IntegrationStatus.NeedsReauth
        );
        await RevokedBotSeed.BanAsync(db, ChannelId, BotTwitchId, T0);

        (await ItemsAsync(db))
            .Select(item => item.Kind)
            .Should()
            .BeEquivalentTo("bot_banned", "integration_token_dead");
    }

    [Fact]
    public async Task A_ban_in_another_channel_raises_nothing_here()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            AuthEnums.IntegrationStatus.Connected,
            botIsModerator: true
        );
        await RevokedBotSeed.BanAsync(db, Guid.CreateVersion7(), BotTwitchId, T0);

        (await ItemsAsync(db)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_ban_of_the_shared_bot_is_no_news_where_the_streamer_speaks_themselves()
    {
        await using ActionRequiredInboxServiceTestDbContext db = await SeedAsync(
            AuthEnums.IntegrationStatus.Connected,
            botChoice: AuthEnums.BotChoice.Streamer
        );
        await RevokedBotSeed.BanAsync(db, ChannelId, BotTwitchId, T0);

        (await ItemsAsync(db)).Should().BeEmpty();
    }

    private static async Task<List<ActionRequiredItemDto>> ItemsAsync(
        ActionRequiredInboxServiceTestDbContext db
    ) =>
        (
            await ActionRequiredInboxHarness
                .Create(db, new FakeTimeProvider(T0))
                .GetItemsAsync(ChannelId)
        ).Value;

    /// <summary>A banned bot is also not a moderator any more; that alone must not add a second entry.</summary>
    private static async Task<ActionRequiredInboxServiceTestDbContext> SeedAsync(
        string status,
        bool botIsModerator = false,
        string botChoice = AuthEnums.BotChoice.Shared
    )
    {
        ActionRequiredInboxServiceTestDbContext db = ActionRequiredInboxServiceTestDbContext.New();
        db.Channels.Add(
            new()
            {
                Id = ChannelId,
                Name = "streamer",
                NameNormalized = "streamer",
                TwitchChannelId = "100",
                IsOnboarded = true,
                BotChoice = botChoice,
                BotIsModerator = botIsModerator,
                BotModeratorStatusBotUserId = BotTwitchId,
                BotModeratorStatusChangedAt = T0,
            }
        );
        db.BotAccounts.Add(
            new()
            {
                IdentityType = AuthEnums.BotIdentityType.Shared,
                Platform = AuthEnums.Platform.Twitch,
                BotUserId = BotTwitchId,
                BotUsername = BotLogin,
                ConnectionId = Guid.NewGuid(),
            }
        );
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = ChannelId,
                Provider = AuthEnums.IntegrationProvider.Twitch,
                ProviderAccountId = "100",
                Status = status,
            }
        );
        await db.SaveChangesAsync();
        return db;
    }
}
