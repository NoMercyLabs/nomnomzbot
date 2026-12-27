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
/// A schedule segment title or stream marker description the text filter flags is refused with a bad
/// request before Twitch is called; clean text reaches Twitch unchanged.
/// </summary>
public sealed class LiveOpsControllerTextGateTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000dd003");

    private static (
        LiveOpsController Controller,
        ITwitchScheduleApi Schedule,
        ITwitchStreamsApi Streams
    ) Build()
    {
        ITwitchScheduleApi schedule = Substitute.For<ITwitchScheduleApi>();
        ITwitchStreamsApi streams = Substitute.For<ITwitchStreamsApi>();
        schedule
            .CreateSegmentAsync(
                Arg.Any<Guid>(),
                Arg.Any<CreateScheduleSegmentRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchSchedule>("stop here"));
        schedule
            .UpdateSegmentAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<UpdateScheduleSegmentRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchSchedule>("stop here"));
        streams
            .CreateStreamMarkerAsync(
                Arg.Any<Guid>(),
                Arg.Any<string?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<TwitchStreamMarker>("stop here"));
        ITwitchPollsApi polls = Substitute.For<ITwitchPollsApi>();
        ITwitchPredictionsApi predictions = Substitute.For<ITwitchPredictionsApi>();
        LiveOpsController controller = new(
            polls,
            predictions,
            Substitute.For<ITwitchRaidsApi>(),
            Substitute.For<ITwitchAdsApi>(),
            Substitute.For<ITwitchClipsApi>(),
            schedule,
            new LiveOpsService(polls, predictions, streams, new TtsProfanityCensor()),
            Substitute.For<IChannelService>(),
            Substitute.For<IRaidScoringRulesStore>()
        );
        return (controller, schedule, streams);
    }

    private static CreateScheduleSegmentRequest NewSegment(string title) =>
        new(DateTimeOffset.UtcNow.AddDays(1), "Europe/Amsterdam", "60", Title: title);

    private static void AssertRefused(IActionResult result)
    {
        BadRequestObjectResult bad = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        StatusResponseDto<object> body = bad
            .Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Subject;
        body.Code.Should().Be("TEXT_FLAGGED");
    }

    [Fact]
    public async Task A_new_segment_with_a_flagged_title_is_refused_and_never_reaches_twitch()
    {
        (LiveOpsController controller, ITwitchScheduleApi schedule, _) = Build();

        IActionResult result = await controller.CreateScheduleSegment(
            Channel.ToString(),
            NewSegment("What a shit stream"),
            default
        );

        AssertRefused(result);
        await schedule.DidNotReceiveWithAnyArgs().CreateSegmentAsync(default, default!);
    }

    [Fact]
    public async Task A_new_segment_with_a_clean_title_reaches_twitch_unchanged()
    {
        (LiveOpsController controller, ITwitchScheduleApi schedule, _) = Build();

        await controller.CreateScheduleSegment(
            Channel.ToString(),
            NewSegment("Cozy coding"),
            default
        );

        await schedule
            .Received(1)
            .CreateSegmentAsync(
                Channel,
                Arg.Is<CreateScheduleSegmentRequest>(r => r.Title == "Cozy coding"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_edited_segment_with_a_flagged_title_is_refused_and_never_reaches_twitch()
    {
        (LiveOpsController controller, ITwitchScheduleApi schedule, _) = Build();

        IActionResult result = await controller.UpdateScheduleSegment(
            Channel.ToString(),
            "seg-1",
            new UpdateScheduleSegmentRequest(Title: "Total bullshit"),
            default
        );

        AssertRefused(result);
        await schedule.DidNotReceiveWithAnyArgs().UpdateSegmentAsync(default, default!, default!);
    }

    [Fact]
    public async Task An_edited_segment_with_a_clean_title_reaches_twitch_unchanged()
    {
        (LiveOpsController controller, ITwitchScheduleApi schedule, _) = Build();

        await controller.UpdateScheduleSegment(
            Channel.ToString(),
            "seg-1",
            new UpdateScheduleSegmentRequest(Title: "Cozy coding"),
            default
        );

        await schedule
            .Received(1)
            .UpdateSegmentAsync(
                Channel,
                "seg-1",
                Arg.Is<UpdateScheduleSegmentRequest>(r => r.Title == "Cozy coding"),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task A_marker_with_a_flagged_description_is_refused_and_never_reaches_twitch()
    {
        (LiveOpsController controller, _, ITwitchStreamsApi streams) = Build();

        IActionResult result = await controller.CreateStreamMarker(
            Channel.ToString(),
            new LiveOpsController.CreateMarkerDto("This part is crap"),
            default
        );

        AssertRefused(result);
        await streams.DidNotReceiveWithAnyArgs().CreateStreamMarkerAsync(default);
    }

    [Fact]
    public async Task A_marker_with_a_clean_description_reaches_twitch_unchanged()
    {
        (LiveOpsController controller, _, ITwitchStreamsApi streams) = Build();

        await controller.CreateStreamMarker(
            Channel.ToString(),
            new LiveOpsController.CreateMarkerDto("Boss fight start"),
            default
        );

        await streams
            .Received(1)
            .CreateStreamMarkerAsync(Channel, "Boss fight start", Arg.Any<CancellationToken>());
    }
}
