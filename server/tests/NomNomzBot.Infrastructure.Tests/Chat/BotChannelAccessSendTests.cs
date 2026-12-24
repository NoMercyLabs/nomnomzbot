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
using NomNomzBot.Domain.Chat.Interfaces;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Chat;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Every line the bot sends by itself goes through <see cref="ChatPlatformRouter"/>, so a channel that banned or
/// disconnected the bot is kept quiet there, and only there.
/// </summary>
public sealed class BotChannelAccessSendTests
{
    private static readonly Guid Channel = Guid.Parse("0192b000-0000-7000-8000-0000000000f1");
    private static readonly Guid OtherChannel = Guid.Parse("0192b000-0000-7000-8000-0000000000f2");
    private const string BotId = "dedicated-bot-1";

    [Theory]
    [InlineData(AuthEnums.IntegrationStatus.NeedsReauth)]
    [InlineData(AuthEnums.IntegrationStatus.DecryptFailed)]
    public async Task A_disconnected_channel_gets_no_line_and_no_reply(string status)
    {
        (ChatPlatformRouter router, IChatPlatform twitch, AuthDbContext db) =
            await ChatPlatformRouterBotLinePrefixTests.BuildAsync(Channel, null, true);
        await SeedConnectionAsync(db, status);

        bool sent = await router.SendMessageAsync(Channel, "hello chat");
        await router.SendReplyAsync(Channel, "message-1", "hello you");

        sent.Should().BeFalse();
        await ReceivedNothingAsync(twitch);
    }

    [Fact]
    public async Task A_channel_that_banned_the_bot_gets_no_line_and_no_reply()
    {
        (ChatPlatformRouter router, IChatPlatform twitch, AuthDbContext db) =
            await ChatPlatformRouterBotLinePrefixTests.BuildAsync(Channel, null, true);
        await SeedConnectionAsync(db, AuthEnums.IntegrationStatus.Connected);
        await RevokedBotSeed.BanAsync(db, Channel, BotId, DateTime.UtcNow);

        bool sent = await router.SendMessageAsync(Channel, "hello chat");
        await router.SendReplyAsync(Channel, "message-1", "hello you");

        sent.Should().BeFalse();
        await ReceivedNothingAsync(twitch);
    }

    [Fact]
    public async Task A_ban_or_a_sign_out_in_another_channel_silences_nothing_here()
    {
        (ChatPlatformRouter router, IChatPlatform twitch, AuthDbContext db) =
            await ChatPlatformRouterBotLinePrefixTests.BuildAsync(Channel, null, true);
        await SeedConnectionAsync(db, AuthEnums.IntegrationStatus.NeedsReauth, OtherChannel);
        await RevokedBotSeed.BanAsync(db, OtherChannel, BotId, DateTime.UtcNow);

        bool sent = await router.SendMessageAsync(Channel, "hello chat");

        sent.Should().BeTrue();
        await twitch
            .Received(1)
            .SendMessageAsync(Channel, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private static async Task ReceivedNothingAsync(IChatPlatform twitch)
    {
        await twitch
            .DidNotReceive()
            .SendMessageAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await twitch
            .DidNotReceive()
            .SendReplyAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    private static async Task SeedConnectionAsync(
        AuthDbContext db,
        string status,
        Guid? broadcasterId = null
    )
    {
        db.IntegrationConnections.Add(
            new()
            {
                BroadcasterId = broadcasterId ?? Channel,
                Provider = AuthEnums.IntegrationProvider.Twitch,
                ProviderAccountId = "tw-1",
                Status = status,
            }
        );
        await db.SaveChangesAsync();
    }
}
