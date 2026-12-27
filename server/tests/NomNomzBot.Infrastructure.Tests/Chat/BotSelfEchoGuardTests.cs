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
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Domain.Integrations.Events;
using NomNomzBot.Infrastructure.Chat.EventHandlers;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves which inbound lines are the bot's own, against the real database: a line of a bot account always is,
/// a line of an account the bot shares with a person is only when it carries the mark, and nobody else's line
/// ever is, mark or not. Also proves a bot that connects or disconnects changes the answer at once.
/// </summary>
public sealed class BotSelfEchoGuardTests : IDisposable
{
    private static readonly Guid Twitch = Guid.Parse("0199c000-0000-7000-8000-0000000000c1");
    private static readonly Guid OtherTwitch = Guid.Parse("0199c000-0000-7000-8000-0000000000c2");
    private static readonly Guid Kick = Guid.Parse("0199c000-0000-7000-8000-0000000000c3");
    private static readonly Guid YouTube = Guid.Parse("0199c000-0000-7000-8000-0000000000c4");

    private const string Marked = BotEmittedLine.Marker + "!cmd";

    private readonly SelfEchoGuardDatabase _database = new();

    public BotSelfEchoGuardTests()
    {
        _database.AddChannel(Twitch, AuthEnums.Platform.Twitch, "owner-twitch");
        _database.AddChannel(OtherTwitch, AuthEnums.Platform.Twitch, "other-owner");
        _database.AddChannel(Kick, AuthEnums.Platform.Kick, "owner-kick");
        _database.AddChannel(YouTube, AuthEnums.Platform.YouTube, "owner-youtube");
    }

    private static readonly string[] AllPlatforms =
    [
        AuthEnums.Platform.Twitch,
        AuthEnums.Platform.Kick,
        AuthEnums.Platform.YouTube,
    ];

    public static TheoryData<string> Platforms => [.. AllPlatforms];

    private static Guid TenantOn(string provider) =>
        provider switch
        {
            AuthEnums.Platform.Kick => Kick,
            AuthEnums.Platform.YouTube => YouTube,
            _ => Twitch,
        };

    private Task<bool> IsBotLineAsync(string provider, string senderId, string message) =>
        _database.Guard.ShouldSuppressAsync(TenantOn(provider), provider, senderId, message);

    [Theory]
    [MemberData(nameof(Platforms))]
    public async Task A_viewers_marked_line_is_a_viewer_line(string provider)
    {
        _database.AddSharedBot(AuthEnums.Platform.Twitch, "shared-bot");

        (await IsBotLineAsync(provider, "viewer-1", Marked))
            .Should()
            .BeFalse(
                "anybody can paste the mark; only an account the bot sends from makes it count"
            );
    }

    [Theory]
    [MemberData(nameof(Platforms))]
    public async Task The_owners_line_is_the_bots_only_when_it_carries_the_mark(string provider)
    {
        (await IsBotLineAsync(provider, $"owner-{provider}", Marked)).Should().BeTrue();
        (await IsBotLineAsync(provider, $"owner-{provider}", "!cmd"))
            .Should()
            .BeFalse("the streamer types commands on that same account");
    }

    [Fact]
    public async Task Another_channels_owner_is_a_viewer_here()
    {
        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "other-owner", Marked)).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Platforms))]
    public async Task A_custom_bots_line_is_always_the_bots(string provider)
    {
        _database.AddCustomBot(TenantOn(provider), provider, "custom-bot");

        (await IsBotLineAsync(provider, "custom-bot", "no mark")).Should().BeTrue();
        (await IsBotLineAsync(provider, "custom-bot", Marked)).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Platforms))]
    public async Task A_shared_bot_is_recognized_on_its_own_platform_beside_shared_bots_elsewhere(
        string provider
    )
    {
        foreach (string platform in AllPlatforms)
            _database.AddSharedBot(platform, $"shared-{platform}");

        (await IsBotLineAsync(provider, $"shared-{provider}", "no mark")).Should().BeTrue();
    }

    [Theory]
    [InlineData(AuthEnums.Platform.Kick)]
    [InlineData(AuthEnums.Platform.YouTube)]
    public async Task A_custom_bot_on_twitch_does_not_hide_the_shared_bot_of_another_platform(
        string provider
    )
    {
        _database.AddCustomBot(TenantOn(provider), AuthEnums.Platform.Twitch, "custom-bot");
        _database.AddSharedBot(provider, "shared-bot");

        (await IsBotLineAsync(provider, "shared-bot", "no mark")).Should().BeTrue();
    }

    [Fact]
    public async Task A_bot_account_on_another_platform_is_a_viewer_here()
    {
        _database.AddSharedBot(AuthEnums.Platform.Twitch, "678");

        (await IsBotLineAsync(AuthEnums.Platform.Kick, "678", Marked)).Should().BeFalse();
    }

    [Fact]
    public async Task Beside_a_custom_bot_the_shared_bot_only_speaks_for_the_channel_when_marked()
    {
        _database.AddSharedBot(AuthEnums.Platform.Twitch, "shared-bot");
        _database.AddCustomBot(Twitch, AuthEnums.Platform.Twitch, "custom-bot");

        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "shared-bot", "x")).Should().BeFalse();
        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "shared-bot", Marked))
            .Should()
            .BeTrue("the send falls back to the shared bot when the custom one cannot sign");
        (
            await _database.Guard.ShouldSuppressAsync(
                OtherTwitch,
                AuthEnums.Platform.Twitch,
                "shared-bot",
                "x"
            )
        )
            .Should()
            .BeTrue("another channel without a custom bot still speaks through the shared bot");
    }

    [Fact]
    public async Task An_owner_account_registered_as_the_bot_can_still_type_commands()
    {
        _database.AddCustomBot(Twitch, AuthEnums.Platform.Twitch, "owner-twitch");

        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "owner-twitch", "!cmd"))
            .Should()
            .BeFalse();
        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "owner-twitch", Marked)).Should().BeTrue();
    }

    [Fact]
    public async Task A_kick_bot_that_connects_and_disconnects_changes_the_answer_at_once()
    {
        BotIdentityCacheInvalidationHandler handler = new(_database.Guard);
        (await IsBotLineAsync(AuthEnums.Platform.Kick, "kick-bot-1", "x")).Should().BeFalse();

        _database.AddKickBotConnection(Kick, "kick-bot-1");
        await handler.HandleAsync(
            new IntegrationConnectedEvent
            {
                BroadcasterId = Kick,
                ConnectionId = Guid.NewGuid(),
                Provider = AuthEnums.IntegrationProvider.KickBot,
                ProviderAccountId = "kick-bot-1",
            }
        );
        (await IsBotLineAsync(AuthEnums.Platform.Kick, "kick-bot-1", "x")).Should().BeTrue();

        await ChangeKickBotAsync(connection =>
            connection.Status = AuthEnums.IntegrationStatus.Revoked
        );
        await handler.HandleAsync(
            new IntegrationDisconnectedEvent
            {
                BroadcasterId = Kick,
                ConnectionId = Guid.NewGuid(),
                Provider = AuthEnums.IntegrationProvider.KickBot,
                Reason = "user",
            }
        );
        (await IsBotLineAsync(AuthEnums.Platform.Kick, "kick-bot-1", Marked)).Should().BeFalse();

        // A reconnect of the same row publishes no connected event, only the stored tokens.
        await ChangeKickBotAsync(connection =>
        {
            connection.Status = AuthEnums.IntegrationStatus.Connected;
            connection.ProviderAccountId = "kick-bot-2";
        });
        await handler.HandleAsync(
            new IntegrationTokenRefreshedEvent
            {
                BroadcasterId = Kick,
                ConnectionId = Guid.NewGuid(),
                Provider = AuthEnums.IntegrationProvider.KickBot,
                ExpiresAt = DateTime.UtcNow,
            }
        );
        (await IsBotLineAsync(AuthEnums.Platform.Kick, "kick-bot-2", "x")).Should().BeTrue();
    }

    [Fact]
    public async Task A_kick_bot_connected_on_the_main_channel_is_known_on_the_kick_channel_at_once()
    {
        Guid owner = Guid.CreateVersion7();
        Guid main = Guid.CreateVersion7();
        Guid kick = Guid.CreateVersion7();
        _database.AddChannel(main, AuthEnums.Platform.Twitch, "second-twitch", owner);
        _database.AddChannel(kick, AuthEnums.Platform.Kick, "second-kick", owner);
        (await IsKickBotLineAsync(kick)).Should().BeFalse();

        _database.AddKickBotConnection(main, "kick-bot-1");
        await new BotIdentityCacheInvalidationHandler(_database.Guard).HandleAsync(
            new IntegrationConnectedEvent
            {
                BroadcasterId = main,
                ConnectionId = Guid.NewGuid(),
                Provider = AuthEnums.IntegrationProvider.KickBot,
                ProviderAccountId = "kick-bot-1",
            }
        );

        (await IsKickBotLineAsync(kick)).Should().BeTrue();
        (await IsKickBotLineAsync(Kick))
            .Should()
            .BeFalse("the bot of another streamer is a viewer here");
    }

    private Task<bool> IsKickBotLineAsync(Guid kickChannelId) =>
        _database.Guard.ShouldSuppressAsync(
            kickChannelId,
            AuthEnums.Platform.Kick,
            "kick-bot-1",
            "x"
        );

    [Fact]
    public async Task A_custom_bot_that_disconnects_becomes_a_viewer_at_once()
    {
        _database.AddCustomBot(Twitch, AuthEnums.Platform.Twitch, "custom-bot");
        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "custom-bot", "x")).Should().BeTrue();

        await using (AppDbContext db = _database.NewContext())
        {
            ChannelBotAuthorization authorization = await db
                .ChannelBotAuthorizations.IgnoreQueryFilters()
                .SingleAsync();
            authorization.IsActive = false;
            await db.SaveChangesAsync();
        }
        _database.Guard.InvalidateTenant(Twitch);

        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "custom-bot", Marked)).Should().BeFalse();
    }

    [Fact]
    public async Task A_shared_bot_that_connects_is_known_to_every_channel_at_once()
    {
        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "shared-bot", "x")).Should().BeFalse();

        _database.AddSharedBot(AuthEnums.Platform.Twitch, "shared-bot");
        _database.Guard.InvalidateAll();

        (await IsBotLineAsync(AuthEnums.Platform.Twitch, "shared-bot", "x")).Should().BeTrue();
    }

    private async Task ChangeKickBotAsync(Action<IntegrationConnection> change)
    {
        await using AppDbContext db = _database.NewContext();
        change(await db.IntegrationConnections.IgnoreQueryFilters().SingleAsync());
        await db.SaveChangesAsync();
    }

    public void Dispose() => _database.Dispose();
}
