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
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>The visual editor's OBS routes: <c>GET scene-layout</c> needs the scene-read action, passes the layout
/// through, and answers an empty layout at 200 when OBS is not connected (like the other OBS reads);
/// <c>POST scene-layout/edits</c> needs the control action and hands the edits and the overlay origin to the editor
/// service. Both answer 403 while the editor's flag is off.</summary>
public sealed class ObsControllerSceneLayoutTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f7b4");
    private const string OverlayBase = "https://bot.example.test";

    private static ObsController Build()
    {
        IConfiguration configuration = Substitute.For<IConfiguration>();
        configuration["OverlayBaseUrl"].Returns(OverlayBase);
        return new(
            Substitute.For<IObsConnectionService>(),
            Substitute.For<IObsControlService>(),
            Substitute.For<IObsBridgeRegistry>(),
            configuration
        );
    }

    private static IObsLayoutEditorService Editor(Result<ObsSceneLayoutDto> layout)
    {
        IObsLayoutEditorService editor = Substitute.For<IObsLayoutEditorService>();
        editor.GetSceneLayoutAsync(Channel, Arg.Any<CancellationToken>()).Returns(layout);
        return editor;
    }

    [Fact]
    public void The_edits_route_is_a_post_that_needs_the_control_action()
    {
        MethodInfo method = typeof(ObsController).GetMethod(
            nameof(ObsController.ApplySceneLayoutEdits)
        )!;

        method.GetCustomAttribute<HttpPostAttribute>()!.Template.Should().Be("scene-layout/edits");
        method.GetCustomAttribute<RequireActionAttribute>()!.ActionKey.Should().Be("obs:control");
    }

    [Fact]
    public void The_edits_route_is_rate_limited_at_120_a_minute_per_person_one_edit_per_finished_drag()
    {
        MethodInfo method = typeof(ObsController).GetMethod(
            nameof(ObsController.ApplySceneLayoutEdits)
        )!;

        method
            .GetCustomAttribute<EnableRateLimitingAttribute>()!
            .PolicyName.Should()
            .Be(RateLimitPolicyNames.WriteCheap);
        WriteCheapRateLimitPolicy.PermitLimit.Should().Be(120);
        WriteCheapRateLimitPolicy.Window.Should().Be(TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task With_the_flag_off_all_three_routes_answer_403()
    {
        IObsLayoutEditorService editor = Editor(
            Errors.FeatureNotEnabled("visual editor").ToTyped<ObsSceneLayoutDto>()
        );
        editor
            .ApplyEditsAsync(
                Channel,
                Arg.Any<ObsLayoutEditsRequest>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Errors.FeatureNotEnabled("visual editor").ToTyped<ObsLayoutEditsResult>());

        editor
            .GetInputKindsAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(
                Errors.FeatureNotEnabled("visual editor").ToTyped<IReadOnlyList<ObsInputKindDto>>()
            );

        IActionResult layout = await Build().GetSceneLayout(Channel, editor, default);
        IActionResult kinds = await Build().GetInputKinds(Channel, editor, default);
        IActionResult edits = await Build()
            .ApplySceneLayoutEdits(Channel, new([]), editor, default);

        kinds.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        layout.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        edits.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
    }

    [Fact]
    public async Task The_edits_go_to_the_editor_service_with_the_overlay_origin_and_its_result_comes_back()
    {
        ObsLayoutEditsRequest request = new(
            [new(ObsLayoutEditType.SetEnabled, "Main", 1, Enabled: false)],
            DryRun: true
        );
        ObsLayoutEditsResult outcome = new(
            [
                new(
                    0,
                    ObsLayoutEditType.SetEnabled,
                    ObsLayoutEditStatus.Valid,
                    null,
                    ["Main"],
                    true,
                    false
                ),
            ],
            null
        );
        IObsLayoutEditorService editor = Substitute.For<IObsLayoutEditorService>();
        editor
            .ApplyEditsAsync(Channel, request, OverlayBase, Arg.Any<CancellationToken>())
            .Returns(Result.Success(outcome));

        IActionResult result = await Build()
            .ApplySceneLayoutEdits(Channel, request, editor, default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should()
            .BeOfType<StatusResponseDto<ObsLayoutEditsResult>>()
            .Subject.Data.Should()
            .Be(outcome);
    }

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
        IActionResult result = await Build()
            .GetSceneLayout(Channel, Editor(Result.Success(layout)), default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should()
            .BeOfType<StatusResponseDto<ObsSceneLayoutDto>>()
            .Subject.Data.Should()
            .Be(layout);
    }

    [Theory]
    [InlineData("OBS_DISABLED", ObsLayoutUnavailableReason.NotConnected)]
    [InlineData("OBS_NOT_CONNECTED", ObsLayoutUnavailableReason.NotConnected)]
    [InlineData("OBS_WRONG_MODE", ObsLayoutUnavailableReason.NotConnected)]
    [InlineData("OBS_BRIDGE_OFFLINE", ObsLayoutUnavailableReason.BridgeOffline)]
    [InlineData("OBS_TIMEOUT", ObsLayoutUnavailableReason.Timeout)]
    public async Task Answers_an_empty_layout_at_200_with_the_reason_obs_is_unavailable(
        string errorCode,
        ObsLayoutUnavailableReason reason
    )
    {
        IObsLayoutEditorService editor = Editor(
            Result.Failure<ObsSceneLayoutDto>("OBS is not reachable.", errorCode)
        );

        IActionResult result = await Build().GetSceneLayout(Channel, editor, default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ObsSceneLayoutDto data = ((StatusResponseDto<ObsSceneLayoutDto>)ok.Value!).Data!;
        data.Scenes.Should().BeEmpty();
        data.CurrentProgramScene.Should().BeNull();
        data.Canvas.Should().Be(new ObsCanvasSizeDto(0, 0));
        data.Unavailable.Should().Be(reason);
    }
}
