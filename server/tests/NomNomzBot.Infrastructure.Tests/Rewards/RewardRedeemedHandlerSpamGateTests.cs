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
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Rewards.Events;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards;

/// <summary>
/// The spam gate runs first on a redemption that carries viewer text: spam text is never spoken and
/// nothing else of the redemption runs. Clean text is spoken as before, and a replay never calls the gate.
/// </summary>
public sealed class RewardRedeemedHandlerSpamGateTests
{
    private const string Typed = "follow me for free viewers at spam.example";

    private static async Task<(
        RewardRedeemedHandlerTests.Harness H,
        IViewerTextSpamGate Gate
    )> BuildAsync(bool spam)
    {
        IViewerTextSpamGate gate = Substitute.For<IViewerTextSpamGate>();
        gate.BlocksAsync(Arg.Any<ViewerTextEntry>(), Arg.Any<CancellationToken>()).Returns(spam);
        RewardRedeemedHandlerTests.Harness h = RewardRedeemedHandlerTests.Build(
            configure: services => services.AddSingleton(gate)
        );
        h.Executor.RunByHandAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<string?>(),
                Arg.Any<Dictionary<string, string>>(),
                EventResponseRun.Replay,
                Arg.Any<CancellationToken>()
            )
            .Returns(EventResponseOutcome.None);
        h.Db.Rewards.Add(
            new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = RewardRedeemedHandlerTests.Channel,
                Title = "Text-to-Speech Message",
                TwitchRewardId = "tw-spam-1",
                SpeaksViaTts = true,
            }
        );
        await h.Db.SaveChangesAsync();
        return (h, gate);
    }

    private static RewardRedeemedEvent Redemption() =>
        new()
        {
            BroadcasterId = RewardRedeemedHandlerTests.Channel,
            RewardId = "tw-spam-1",
            RewardTitle = "Text-to-Speech Message",
            RedemptionId = "redemption-spam-1",
            UserId = RewardRedeemedHandlerTests.ViewerTwitchId,
            UserLogin = "viewerlogin",
            UserDisplayName = "Viewer",
            Cost = 100,
            UserInput = Typed,
        };

    private static List<TtsSpeakRequest> Spoken(RewardRedeemedHandlerTests.Harness h) =>
        h
            .Tts.ReceivedCalls()
            .Where(call =>
                call.GetMethodInfo().Name == nameof(ITtsDispatchService.RequestSpeakAsync)
            )
            .Select(call => (TtsSpeakRequest)call.GetArguments()[0]!)
            .ToList();

    [Fact]
    public async Task Spam_text_is_not_spoken_and_the_gate_got_the_viewer_and_text()
    {
        (RewardRedeemedHandlerTests.Harness h, IViewerTextSpamGate gate) = await BuildAsync(true);

        await h.Handler.HandleAsync(Redemption());

        Spoken(h).Should().BeEmpty();
        await gate.Received(1)
            .BlocksAsync(
                Arg.Is<ViewerTextEntry>(entry =>
                    entry.BroadcasterId == RewardRedeemedHandlerTests.Channel
                    && entry.PlatformUserId == RewardRedeemedHandlerTests.ViewerTwitchId
                    && entry.SourceId == "redemption-spam-1"
                    && entry.Text == Typed
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task Clean_text_is_spoken_exactly_as_typed()
    {
        (RewardRedeemedHandlerTests.Harness h, IViewerTextSpamGate _) = await BuildAsync(false);

        await h.Handler.HandleAsync(Redemption());

        Spoken(h).Should().ContainSingle().Subject.Text.Should().Be(Typed);
    }

    [Fact]
    public async Task A_replay_never_calls_the_gate()
    {
        (RewardRedeemedHandlerTests.Harness h, IViewerTextSpamGate gate) = await BuildAsync(true);

        await h.Handler.ReplayAsync(Redemption(), CancellationToken.None);

        await gate.DidNotReceiveWithAnyArgs().BlocksAsync(default!);
    }
}
