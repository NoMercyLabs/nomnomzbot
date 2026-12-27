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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Infrastructure.Stream.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Stream.PipelineActions;

/// <summary>A payout of channel points cannot be undone, so it goes to the named outcome or to nobody.</summary>
public sealed class EndPredictionActionTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000b305");

    private static TwitchPrediction Prediction(
        string status,
        string? winningOutcomeId,
        params string[] outcomes
    ) =>
        new(
            Id: "prediction-1",
            BroadcasterId: "tw-1",
            BroadcasterName: "Streamer",
            BroadcasterLogin: "streamer",
            Title: "Will I win?",
            WinningOutcomeId: winningOutcomeId,
            Outcomes:
            [
                .. outcomes.Select(
                    (title, index) =>
                        new TwitchPredictionOutcome($"o{index + 1}", title, 3, 500, null, "BLUE")
                ),
            ],
            PredictionWindow: 120,
            Status: status,
            CreatedAt: DateTimeOffset.UnixEpoch,
            EndedAt: null,
            LockedAt: null
        );

    private static ITwitchPredictionsApi Twitch(params string[] outcomes)
    {
        ITwitchPredictionsApi twitch = Substitute.For<ITwitchPredictionsApi>();
        twitch
            .GetPredictionsAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyList<string>?>(),
                Arg.Any<TwitchPageRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Success(
                    new TwitchPage<TwitchPrediction>(
                        [Prediction("LOCKED", null, outcomes)],
                        null,
                        1
                    )
                )
            );
        twitch
            .EndPredictionAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(call =>
                Result.Success(Prediction(call.ArgAt<string>(2), call.ArgAt<string?>(3), outcomes))
            );
        return twitch;
    }

    private static PipelineExecutionContext Run() =>
        new()
        {
            BroadcasterId = Channel,
            TriggeredByUserId = "tw-1",
            TriggeredByDisplayName = "Streamer",
            MessageId = "m1",
            RawMessage = "!payout",
        };

    private static ActionDefinition PayOut(string winner) =>
        new()
        {
            Type = "end_prediction",
            Parameters = new()
            {
                ["result"] = JsonSerializer.SerializeToElement("resolve"),
                ["winner"] = JsonSerializer.SerializeToElement(winner),
            },
        };

    [Theory]
    [InlineData("no", "o2", "No")]
    [InlineData("1", "o1", "Yes")]
    public async Task The_named_or_numbered_outcome_is_paid(
        string winner,
        string paidOutcomeId,
        string paidTitle
    )
    {
        ITwitchPredictionsApi twitch = Twitch("Yes", "No");
        PipelineExecutionContext run = Run();

        ActionResult result = await new EndPredictionAction(twitch).ExecuteAsync(
            run,
            PayOut(winner)
        );

        result.Succeeded.Should().BeTrue(result.ErrorMessage);
        await twitch
            .Received(1)
            .EndPredictionAsync(
                Channel,
                "prediction-1",
                "RESOLVED",
                paidOutcomeId,
                Arg.Any<CancellationToken>()
            );
        run.Variables["prediction.winner"].Should().Be(paidTitle);
    }

    [Theory]
    [InlineData("Ye")]
    [InlineData("3")]
    [InlineData("0")]
    [InlineData("")]
    [InlineData("{args.1}")]
    public async Task Nobody_is_paid_when_the_winner_is_not_one_of_the_outcomes(string winner)
    {
        ITwitchPredictionsApi twitch = Twitch("Yes", "No");

        ActionResult result = await new EndPredictionAction(twitch).ExecuteAsync(
            Run(),
            PayOut(winner)
        );

        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain("1. Yes, 2. No");
        await twitch
            .DidNotReceiveWithAnyArgs()
            .EndPredictionAsync(default, default!, default!, default, default);
    }

    [Fact]
    public async Task Nobody_is_paid_when_two_outcomes_have_the_same_name()
    {
        ITwitchPredictionsApi twitch = Twitch("Yes", "yes");

        ActionResult result = await new EndPredictionAction(twitch).ExecuteAsync(
            Run(),
            PayOut("yes")
        );

        result.Succeeded.Should().BeFalse();
        await twitch
            .DidNotReceiveWithAnyArgs()
            .EndPredictionAsync(default, default!, default!, default, default);
    }
}
