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
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Tts.Dtos;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Domain.Rewards.Events;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// "Skip bot messages" holds on the reward path: a redemption made by the bot account is not spoken when the
/// channel has the setting on, and is spoken when it is off or when a viewer redeems.
/// </summary>
public sealed class RewardRedeemedHandlerSpeechSettingsTests
{
    private const string BotTwitchId = "bot-twitch-1";

    private static TtsConfigDto Config(bool skipBotMessages) =>
        new(
            true,
            "managed",
            "edge",
            null,
            500,
            "everyone",
            skipBotMessages,
            true,
            false,
            false,
            null,
            true,
            false,
            false,
            null,
            false,
            0,
            null,
            null
        );

    private static async Task<int> SpokenCountAsync(bool skipBotMessages, string redeemerTwitchId)
    {
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Config(skipBotMessages)));
        ITwitchBotIdentity bot = Substitute.For<ITwitchBotIdentity>();
        bot.GetBotTwitchUserIdAsync(Arg.Any<CancellationToken>()).Returns(BotTwitchId);

        RewardRedeemedHandlerTests.Harness h = RewardRedeemedHandlerTests.Build(
            configure: services => services.AddSingleton(config).AddSingleton(bot)
        );
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = RewardRedeemedHandlerTests.Channel,
                Title = "Text-to-Speech Message",
                TwitchRewardId = "tw-skip-1",
                SpeaksViaTts = true,
            }
        );
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(
            new RewardRedeemedEvent
            {
                BroadcasterId = RewardRedeemedHandlerTests.Channel,
                RewardId = "tw-skip-1",
                RewardTitle = "Text-to-Speech Message",
                RedemptionId = "redemption-skip-1",
                UserId = redeemerTwitchId,
                UserLogin = "someone",
                UserDisplayName = "Someone",
                Cost = 100,
                UserInput = "hello there",
            }
        );

        return h
            .Tts.ReceivedCalls()
            .Count(c => c.GetMethodInfo().Name == nameof(ITtsDispatchService.RequestSpeakAsync));
    }

    [Fact]
    public async Task A_redemption_by_the_bot_account_is_not_spoken_when_skip_bot_messages_is_on()
    {
        (await SpokenCountAsync(skipBotMessages: true, BotTwitchId)).Should().Be(0);
    }

    [Fact]
    public async Task A_redemption_by_the_bot_account_is_spoken_when_skip_bot_messages_is_off()
    {
        (await SpokenCountAsync(skipBotMessages: false, BotTwitchId)).Should().Be(1);
    }

    [Fact]
    public async Task A_spoken_redemption_with_an_empty_reply_keeps_the_points()
    {
        ITtsConfigService config = Substitute.For<ITtsConfigService>();
        config
            .GetConfigAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(Config(skipBotMessages: false)));
        RewardRedeemedHandlerTests.Harness h = RewardRedeemedHandlerTests.Build(
            configure: services => services.AddSingleton(config)
        );
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = RewardRedeemedHandlerTests.Channel,
                Title = "Text-to-Speech Message",
                TwitchRewardId = "tw-blank-1",
                SpeaksViaTts = true,
                Response = "",
            }
        );
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(
            new RewardRedeemedEvent
            {
                BroadcasterId = RewardRedeemedHandlerTests.Channel,
                RewardId = "tw-blank-1",
                RewardTitle = "Text-to-Speech Message",
                RedemptionId = "redemption-blank-1",
                UserId = RewardRedeemedHandlerTests.ViewerTwitchId,
                UserLogin = "viewer",
                UserDisplayName = "Viewer",
                Cost = 100,
                UserInput = "hello there",
            }
        );

        await h
            .Rewards.DidNotReceiveWithAnyArgs()
            .SetRedemptionStatusAsync(default!, default!, default!, default, default);
        await h.Engine.DidNotReceiveWithAnyArgs().ExecuteAsync(default!, default);
    }

    [Fact]
    public async Task A_redemption_by_a_viewer_is_spoken_when_skip_bot_messages_is_on()
    {
        (await SpokenCountAsync(skipBotMessages: true, RewardRedeemedHandlerTests.ViewerTwitchId))
            .Should()
            .Be(1);
    }
}
