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

using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Raids;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The schedule iCalendar feed (broadcaster-liveops.md §3.5) is a signed-in read behind
/// <c>live-ops:schedule:read</c>. Viewers subscribe to the public Twitch calendar, so no action here may be
/// anonymous: a public calendar address with the overlay key in it also hands out the overlays.
/// </summary>
public sealed class LiveOpsScheduleICalendarTests
{
    private const string Ics = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n";
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");

    private static (LiveOpsController Controller, ITwitchScheduleApi Schedule) Build()
    {
        ITwitchScheduleApi schedule = Substitute.For<ITwitchScheduleApi>();
        LiveOpsController controller = new(
            Substitute.For<ITwitchPollsApi>(),
            Substitute.For<ITwitchPredictionsApi>(),
            Substitute.For<ITwitchRaidsApi>(),
            Substitute.For<ITwitchAdsApi>(),
            Substitute.For<ITwitchClipsApi>(),
            schedule,
            Substitute.For<ITwitchStreamsApi>(),
            Substitute.For<IChannelService>(),
            Substitute.For<IRaidScoringRulesStore>(),
            Substitute.For<ITtsProfanityCensor>()
        );
        return (controller, schedule);
    }

    [Fact]
    public async Task Bearer_snapshot_path_serves_the_ics()
    {
        (LiveOpsController controller, ITwitchScheduleApi schedule) = Build();
        schedule
            .GetICalendarAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(Ics));

        IActionResult result = await controller.GetScheduleICalendar(Channel.ToString(), default);

        ContentResult content = result.Should().BeOfType<ContentResult>().Subject;
        content.Content.Should().Be(Ics);
        content.ContentType.Should().Be("text/calendar");
    }

    [Fact]
    public void Bearer_snapshot_keeps_its_gate()
    {
        MethodInfo bearer = typeof(LiveOpsController).GetMethod(
            nameof(LiveOpsController.GetScheduleICalendar)
        )!;

        bearer
            .GetCustomAttribute<RequireActionAttribute>()!
            .ActionKey.Should()
            .Be("live-ops:schedule:read");
    }

    [Fact]
    public void No_live_ops_action_is_open_to_a_caller_without_a_session()
    {
        typeof(LiveOpsController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
            .Select(method => method.Name)
            .Should()
            .BeEmpty();
    }
}
