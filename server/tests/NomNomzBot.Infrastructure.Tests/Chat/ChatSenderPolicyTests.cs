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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Integrations.Kick;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Only the broadcaster of a channel with its own active custom Twitch bot may send as the bot. The shared
/// platform bot never counts, and a moderator never may, even when the channel has its own bot.
/// </summary>
public sealed class ChatSenderPolicyTests
{
    private static readonly Guid Channel = Guid.Parse("0199f000-0000-7000-8000-0000000000d1");
    private static readonly Guid Moderator = Guid.Parse("0199f000-0000-7000-8000-0000000000d2");

    [Fact]
    public async Task The_broadcaster_may_send_as_the_bot_when_the_channel_has_its_own_custom_bot()
    {
        AuthDbContext db = await ChannelWithBotAsync(AuthEnums.BotIdentityType.Custom);

        Result result = await new ChatSenderPolicy(db).CanSendAsBotAsync(Channel, Channel);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task The_broadcaster_is_refused_when_the_channel_only_has_the_shared_bot()
    {
        AuthDbContext db = await ChannelWithBotAsync(AuthEnums.BotIdentityType.Shared);

        Result result = await new ChatSenderPolicy(db).CanSendAsBotAsync(Channel, Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Only the broadcaster can send as the bot");
    }

    [Fact]
    public async Task A_moderator_is_refused_even_when_the_channel_has_its_own_custom_bot()
    {
        AuthDbContext db = await ChannelWithBotAsync(AuthEnums.BotIdentityType.Custom);

        Result result = await new ChatSenderPolicy(db).CanSendAsBotAsync(Moderator, Channel);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("bot_sender_not_allowed");
    }

    [Fact]
    public async Task The_broadcaster_is_refused_when_the_custom_bot_authorization_was_ended()
    {
        AuthDbContext db = await ChannelWithBotAsync(
            AuthEnums.BotIdentityType.Custom,
            active: false
        );

        Result result = await new ChatSenderPolicy(db).CanSendAsBotAsync(Channel, Channel);

        result.IsFailure.Should().BeTrue();
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public async Task On_kick_only_the_owner_may_and_only_with_a_connected_kick_bot(
        bool asOwner,
        bool withBot,
        bool allowed
    )
    {
        Guid owner = Guid.CreateVersion7();
        KickTokenProviderFixture fixture = new();
        Guid kick = await fixture.AddChannelAsync(AuthEnums.Platform.Kick, "12345", owner);
        if (withBot)
            await fixture.ConnectOwnBotAsync(kick, "777", "bot-token");
        Guid caller = asOwner switch
        {
            true => owner,
            false => Moderator,
        };

        Result result = await new ChatSenderPolicy(fixture.Db).CanSendAsBotAsync(caller, kick);

        result.IsSuccess.Should().Be(allowed);
    }

    private static async Task<AuthDbContext> ChannelWithBotAsync(
        string identityType,
        bool active = true
    )
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        IntegrationConnection connection = new()
        {
            BroadcasterId = Channel,
            Provider = AuthEnums.IntegrationProvider.Twitch,
            ProviderAccountId = "900123",
            Status = "connected",
        };
        db.IntegrationConnections.Add(connection);
        BotAccount bot = new()
        {
            Id = Guid.NewGuid(),
            IdentityType = identityType,
            Platform = AuthEnums.Platform.Twitch,
            BotUserId = "900123",
            BotUsername = "made_up_bot",
            IsActive = true,
            ConnectionId = connection.Id,
        };
        db.BotAccounts.Add(bot);
        db.ChannelBotAuthorizations.Add(
            new()
            {
                Id = Guid.NewGuid(),
                BroadcasterId = Channel,
                BotAccountId = bot.Id,
                AuthorizedAt = DateTime.UtcNow,
                IsActive = active,
            }
        );
        await db.SaveChangesAsync();
        return db;
    }
}
