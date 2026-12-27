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
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Raids;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Tts;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// A poll or prediction whose title or option the text filter flags is refused with a bad request before
/// Twitch is called; clean text reaches Twitch unchanged.
/// </summary>
public sealed class LiveOpsTextGateTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000dd002");

    private static (
        LiveOpsController Controller,
        ITwitchPollsApi Polls,
        ITwitchPredictionsApi Predictions
    ) Build()
    {
        ITwitchPollsApi polls = Substitute.For<ITwitchPollsApi>();
        ITwitchPredictionsApi predictions = Substitute.For<ITwitchPredictionsApi>();
        polls
            .CreatePollAsync(
                Arg.Any<Guid>(),
                Arg.Any<CreatePollRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchPoll>("stop here"));
        predictions
            .CreatePredictionAsync(
                Arg.Any<Guid>(),
                Arg.Any<CreatePredictionRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchPrediction>("stop here"));
        LiveOpsController controller = new(
            polls,
            predictions,
            Substitute.For<ITwitchRaidsApi>(),
            Substitute.For<ITwitchAdsApi>(),
            Substitute.For<ITwitchClipsApi>(),
            Substitute.For<ITwitchScheduleApi>(),
            new LiveOpsService(
                polls,
                predictions,
                Substitute.For<ITwitchStreamsApi>(),
                new TtsProfanityCensor()
            ),
            Substitute.For<IChannelService>(),
            Substitute.For<IRaidScoringRulesStore>()
        );
        return (controller, polls, predictions);
    }

    [Fact]
    public async Task A_poll_with_a_flagged_title_is_refused_and_never_reaches_twitch()
    {
        (LiveOpsController controller, ITwitchPollsApi polls, _) = Build();

        IActionResult result = await controller.CreatePoll(
            Channel.ToString(),
            new LiveOpsController.CreatePollDto("What a shit game", ["Yes", "No"], 60),
            default
        );

        BadRequestObjectResult bad = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        StatusResponseDto<object> body = bad
            .Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Subject;
        body.Code.Should().Be("TEXT_FLAGGED");
        await polls.DidNotReceiveWithAnyArgs().CreatePollAsync(default, default!);
    }

    [Fact]
    public async Task A_poll_with_a_clean_title_reaches_twitch_unchanged()
    {
        (LiveOpsController controller, ITwitchPollsApi polls, _) = Build();

        await controller.CreatePoll(
            Channel.ToString(),
            new LiveOpsController.CreatePollDto("Which game next", ["Yes", "No"], 60),
            default
        );

        await polls
            .Received(1)
            .CreatePollAsync(
                Channel,
                Arg.Is<CreatePollRequest>(r =>
                    r.Title == "Which game next" && r.Choices.Count == 2
                ),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_prediction_with_a_flagged_outcome_is_refused_and_never_reaches_twitch()
    {
        (LiveOpsController controller, _, ITwitchPredictionsApi predictions) = Build();

        IActionResult result = await controller.CreatePrediction(
            Channel.ToString(),
            new LiveOpsController.CreatePredictionDto(
                "Boss fight",
                ["We win", "Total bullshit"],
                60
            ),
            default
        );

        result.Should().BeOfType<BadRequestObjectResult>();
        await predictions.DidNotReceiveWithAnyArgs().CreatePredictionAsync(default, default!);
    }
}
