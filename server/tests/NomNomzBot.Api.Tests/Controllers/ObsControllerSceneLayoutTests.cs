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
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>The <c>GET scene-layout</c> route: it needs the scene-read action, passes the layout through, and
/// answers an empty layout at 200 when OBS is not connected (like the other OBS reads).</summary>
public sealed class ObsControllerSceneLayoutTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f7b4");

    private static ObsController Build(IObsControlService control) =>
        new(
            Substitute.For<IObsConnectionService>(),
            control,
            Substitute.For<IObsBridgeRegistry>(),
            Substitute.For<IConfiguration>()
        );

    [Fact]
    public void The_route_is_a_get_that_needs_the_scene_read_action()
    {
        MethodInfo method = typeof(ObsController).GetMethod(nameof(ObsController.GetSceneLayout))!;

        method.GetCustomAttribute<HttpGetAttribute>()!.Template.Should().Be("scene-layout");
        method
            .GetCustomAttribute<RequireActionAttribute>()!
            .ActionKey.Should()
            .Be("obs:scene:read");
    }

    [Fact]
    public async Task Returns_the_layout_the_service_read()
    {
        ObsSceneLayoutDto layout = new(new(1920, 1080), "Main", [new("Main", [])]);
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .GetSceneLayoutAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(layout));

        IActionResult result = await Build(control).GetSceneLayout(Channel, default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should()
            .BeOfType<StatusResponseDto<ObsSceneLayoutDto>>()
            .Subject.Data.Should()
            .Be(layout);
    }

    [Fact]
    public async Task Answers_an_empty_layout_at_200_when_obs_is_unavailable()
    {
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .GetSceneLayoutAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(
                Result.Failure<ObsSceneLayoutDto>("OBS control is not enabled.", "OBS_DISABLED")
            );

        IActionResult result = await Build(control).GetSceneLayout(Channel, default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ObsSceneLayoutDto data = ((StatusResponseDto<ObsSceneLayoutDto>)ok.Value!).Data!;
        data.Scenes.Should().BeEmpty();
        data.CurrentProgramScene.Should().BeNull();
        data.Canvas.Should().Be(new ObsCanvasSizeDto(0, 0));
    }
}
