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
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Rewards.Events;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// A spoken redemption carries the redeemer's real standing in the channel, not "everyone".
/// </summary>
public sealed class RewardRedeemedHandlerSpeechStandingTests
{
    private static async Task<List<TtsSpeakRequest>> SpeakAsync(CommunityStanding? standing)
    {
        RewardRedeemedHandlerTests.Harness h = RewardRedeemedHandlerTests.Build();
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = RewardRedeemedHandlerTests.Channel,
                Title = "Text-to-Speech Message",
                TwitchRewardId = "tw-standing-1",
                SpeaksViaTts = true,
            }
        );
        if (standing is { } value)
            h.Db.ChannelCommunityStandings.Add(
                new()
                {
                    BroadcasterId = RewardRedeemedHandlerTests.Channel,
                    UserId = RewardRedeemedHandlerTests.ViewerUserId,
                    Standing = value,
                }
            );
        await h.Db.SaveChangesAsync();

        await h.Handler.HandleAsync(
            new RewardRedeemedEvent
            {
                BroadcasterId = RewardRedeemedHandlerTests.Channel,
                RewardId = "tw-standing-1",
                RewardTitle = "Text-to-Speech Message",
                RedemptionId = "redemption-standing-1",
                UserId = RewardRedeemedHandlerTests.ViewerTwitchId,
                UserLogin = "viewerlogin",
                UserDisplayName = "Viewer",
                Cost = 100,
                UserInput = "hello there",
            }
        );

        return h
            .Tts.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(ITtsDispatchService.RequestSpeakAsync))
            .Select(c => (TtsSpeakRequest)c.GetArguments()[0]!)
            .ToList();
    }

    [Fact]
    public async Task A_moderator_redeeming_is_spoken_with_moderator_standing()
    {
        List<TtsSpeakRequest> spoken = await SpeakAsync(CommunityStanding.Moderator);

        spoken.Should().ContainSingle().Subject.CommunityStanding.Should().Be("moderator");
    }

    [Fact]
    public async Task A_plain_viewer_redeeming_is_spoken_with_viewer_standing()
    {
        List<TtsSpeakRequest> spoken = await SpeakAsync(null);

        spoken.Should().ContainSingle().Subject.CommunityStanding.Should().Be("viewer");
    }
}
