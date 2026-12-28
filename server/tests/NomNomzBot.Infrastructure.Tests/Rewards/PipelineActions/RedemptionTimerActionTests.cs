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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Rewards.Dtos;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Rewards.Entities;
using NomNomzBot.Infrastructure.Rewards.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Rewards.PipelineActions;

/// <summary>
/// Completing a timer spends the points of a viewer for good, so the step must never take the timer of another
/// viewer, and must say which redemption it finished.
/// </summary>
public sealed class RedemptionTimerActionTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000b402");

    private static readonly RedemptionTimerDto OfBob = Timer("redemption-bob", "Bob");
    private static readonly RedemptionTimerDto OfAlice = Timer("redemption-alice", "Alice");

    [Fact]
    public async Task Complete_with_a_named_viewer_finishes_their_timer_and_names_the_redemption_it_settled()
    {
        IRedemptionTimerService timers = ServiceWith(OfBob, OfAlice);
        IPipelinePersonService people = Substitute.For<IPipelinePersonService>();
        people
            .FindAsync(Arg.Any<PipelineExecutionContext>(), "@alice", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new PipelinePerson("5005", "alice", "twitch")));

        ActionResult result = await new RedemptionTimerAction(timers, people).ExecuteAsync(
            Run("redemption-bob"),
            Step("complete", viewer: "@alice")
        );

        result.SettledRedemptionId.Should().Be("redemption-alice");
        await timers
            .Received(1)
            .CompleteAsync(Channel.ToString(), OfAlice.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_a_viewer_the_step_refuses_to_choose_between_two_timers()
    {
        IRedemptionTimerService timers = ServiceWith(OfBob, OfAlice);

        ActionResult result = await new RedemptionTimerAction(
            timers,
            Substitute.For<IPipelinePersonService>()
        ).ExecuteAsync(Run(redemptionId: null), Step("complete"));

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Pick a viewer");
        await timers.DidNotReceiveWithAnyArgs().CompleteAsync(default!, default);
    }

    private static RedemptionTimerDto Timer(string redemptionId, string viewer) =>
        new(
            Id: Guid.NewGuid(),
            RedemptionId: redemptionId,
            RewardId: "reward-7",
            RewardTitle: "Wear the hat",
            RedeemedBy: viewer,
            DurationSeconds: 600,
            RemainingSeconds: 300,
            Status: RedemptionTimerStatus.Running,
            StartedAt: new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc)
        );

    private static IRedemptionTimerService ServiceWith(params RedemptionTimerDto[] active)
    {
        IRedemptionTimerService timers = Substitute.For<IRedemptionTimerService>();
        timers
            .ListAsync(Channel.ToString(), Arg.Any<CancellationToken>())
            .Returns(Result.Success<IReadOnlyList<RedemptionTimerDto>>(active));
        foreach (RedemptionTimerDto timer in active)
            timers
                .CompleteAsync(Channel.ToString(), timer.Id, Arg.Any<CancellationToken>())
                .Returns(Result.Success(timer with { Status = RedemptionTimerStatus.Completed }));
        return timers;
    }

    private static PipelineExecutionContext Run(string? redemptionId) =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "1",
            TriggeredByDisplayName = "mod",
            MessageId = "m1",
            RedemptionId = redemptionId,
            RawMessage = "",
        };

    private static ActionDefinition Step(string command, string viewer = "") =>
        new()
        {
            Type = "redemption_timer",
            Parameters = new()
            {
                ["command"] = JsonSerializer.SerializeToElement(command),
                ["viewer"] = JsonSerializer.SerializeToElement(viewer),
            },
        };
}
