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

using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.Transport;
using NomNomzBot.Infrastructure.Platform.Security;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// S-OBS-UI-REMAINDER (deferred trio): proves the hotkey enumeration/trigger, source-screenshot, and
/// raw batch/vendor pass-through routes forward their arguments to <see cref="IObsControlService"/>
/// unchanged and round-trip its real response shape — the same contract every other OBS route in this
/// controller already proves (see <see cref="ObsControllerTransitionsAndFiltersTests"/>).
/// </summary>
public sealed class ObsControllerHotkeysScreenshotAndPassthroughTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f9a1");

    private static ObsController Build(IObsControlService control) =>
        new(
            Substitute.For<IObsConnectionService>(),
            control,
            Substitute.For<IObsBridgeRegistry>(),
            Substitute.For<IConfiguration>()
        );

    private static IAuthorizationService Authorization(bool mayBroadcast)
    {
        IAuthorizationService authorization = Substitute.For<IAuthorizationService>();
        authorization
            .AuthorizeAsync(
                Arg.Any<ClaimsPrincipal>(),
                Arg.Any<object?>(),
                ActionAuthorizationPolicy.For("obs:control:broadcast")
            )
            .Returns(mayBroadcast ? AuthorizationResult.Success() : AuthorizationResult.Failed());
        return authorization;
    }

    [Fact]
    public async Task GetHotkeys_returns_the_services_hotkey_list()
    {
        IReadOnlyList<string> hotkeys = ["OBSBasic.StartStreaming", "ReplayBuffer.Save"];
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .GetHotkeyListAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(hotkeys));

        IActionResult result = await Build(control)
            .GetHotkeys(Channel, Authorization(mayBroadcast: true), default);

        await control.Received(1).GetHotkeyListAsync(Channel, Arg.Any<CancellationToken>());
        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<IReadOnlyList<string>> body = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<IReadOnlyList<string>>>()
            .Subject;
        body.Data.Should().BeEquivalentTo(hotkeys);
    }

    [Fact]
    public async Task GetHotkeys_leaves_out_the_stream_and_record_hotkeys_without_the_broadcast_right()
    {
        IReadOnlyList<string> hotkeys =
        [
            "OBSBasic.StopStreaming",
            "OBSBasic.PauseRecording",
            "OBSBasic.SaveReplayBuffer",
        ];
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .GetHotkeyListAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Success(hotkeys));

        IActionResult result = await Build(control)
            .GetHotkeys(Channel, Authorization(mayBroadcast: false), default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ((StatusResponseDto<IReadOnlyList<string>>)ok.Value!)
            .Data.Should()
            .Equal("OBSBasic.SaveReplayBuffer");
    }

    [Fact]
    public async Task TriggerHotkey_answers_403_for_a_stop_stream_hotkey_and_nothing_reaches_obs()
    {
        Guid helper = Guid.Parse("0192a000-0000-7000-8000-00000000f9a2");
        IActionAuthorizationService rights = Substitute.For<IActionAuthorizationService>();
        rights
            .AuthorizeActionAsync(
                helper,
                Channel,
                "obs:control:broadcast",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(false));
        await using ServiceProvider provider = new ServiceCollection()
            .AddSingleton(rights)
            .BuildServiceProvider();
        IObsTransport obs = Substitute.For<IObsTransport>();
        OutboundSanctionAccessor sanctions = new();
        ObsControlService control = new(
            new BroadcastGuardedObsTransport(
                obs,
                sanctions,
                provider.GetRequiredService<IServiceScopeFactory>()
            )
        );

        using IDisposable acting = sanctions.Begin(
            OutboundSanction.UserAction("obs:control", helper)
        );
        IActionResult result = await Build(control)
            .TriggerHotkey(Channel, new ObsHotkeyTriggerRequest("OBSBasic.StopStreaming"), default);

        ObjectResult refused = result.Should().BeAssignableTo<ObjectResult>().Subject;
        refused.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        refused
            .Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Which.Message.Should()
            .Contain("broadcast control permission");
        obs.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task GetHotkeys_returns_an_empty_list_at_200_when_obs_is_unavailable()
    {
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .GetHotkeyListAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<IReadOnlyList<string>>("not connected", "OBS_NOT_CONNECTED"));

        IActionResult result = await Build(control)
            .GetHotkeys(Channel, Authorization(mayBroadcast: false), default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ((StatusResponseDto<IReadOnlyList<string>>)ok.Value!).Data.Should().BeEmpty();
    }

    [Fact]
    public async Task TriggerHotkey_forwards_the_hotkey_name()
    {
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .TriggerHotkeyAsync(Channel, "OBSBasic.StartStreaming", Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        IActionResult result = await Build(control)
            .TriggerHotkey(
                Channel,
                new ObsHotkeyTriggerRequest("OBSBasic.StartStreaming"),
                default
            );

        await control
            .Received(1)
            .TriggerHotkeyAsync(Channel, "OBSBasic.StartStreaming", Arg.Any<CancellationToken>());
        result.Should().BeOfType<OkObjectResult>();
    }

    [Fact]
    public async Task CaptureScreenshot_forwards_source_and_format_and_returns_the_image_data_uri()
    {
        const string ImageDataUri = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUg==";
        ObsScreenshotRequest request = new("Webcam", "png");
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .ScreenshotAsync(Channel, request, Arg.Any<CancellationToken>())
            .Returns(Result.Success(ImageDataUri));

        IActionResult result = await Build(control).CaptureScreenshot(Channel, request, default);

        await control.Received(1).ScreenshotAsync(Channel, request, Arg.Any<CancellationToken>());
        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<string> body = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<string>>()
            .Subject;
        body.Data.Should().Be(ImageDataUri);
    }

    [Fact]
    public async Task CaptureScreenshot_surfaces_a_failure_when_the_source_is_missing()
    {
        ObsScreenshotRequest request = new("Missing", "png");
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .ScreenshotAsync(Channel, request, Arg.Any<CancellationToken>())
            .Returns(Result.Failure<string>("source not found", "NOT_FOUND"));

        IActionResult result = await Build(control).CaptureScreenshot(Channel, request, default);

        result.Should().NotBeOfType<OkObjectResult>();
    }

    [Theory]
    [InlineData(7, null, null)]
    [InlineData(4097, null, null)]
    [InlineData(null, 7, null)]
    [InlineData(null, 4097, null)]
    [InlineData(null, null, -2)]
    [InlineData(null, null, 101)]
    public async Task CaptureScreenshot_refuses_a_size_or_quality_out_of_range(
        int? width,
        int? height,
        int? quality
    )
    {
        ObsScreenshotRequest request = new("Webcam", "png", width, height, quality);
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .ScreenshotAsync(Channel, request, Arg.Any<CancellationToken>())
            .Returns(Result.Success("data:image/png;base64,AA=="));

        IActionResult result = await Build(control).CaptureScreenshot(Channel, request, default);

        BadRequestObjectResult refused = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        ((StatusResponseDto<object>)refused.Value!).Code.Should().Be("VALIDATION_FAILED");
        control.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(8, 8, -1)]
    [InlineData(4096, 4096, 100)]
    public async Task CaptureScreenshot_accepts_the_ends_of_each_range(
        int width,
        int height,
        int quality
    )
    {
        ObsScreenshotRequest request = new("Webcam", "jpg", width, height, quality);
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .ScreenshotAsync(Channel, request, Arg.Any<CancellationToken>())
            .Returns(Result.Success("data:image/jpg;base64,AA=="));

        IActionResult result = await Build(control).CaptureScreenshot(Channel, request, default);

        result.Should().BeOfType<OkObjectResult>();
        await control.Received(1).ScreenshotAsync(Channel, request, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RawRequestBatch_forwards_the_batch_and_returns_one_response_per_request()
    {
        ObsRequestBatch batch = new([new("GetVersion", null), new("GetSceneList", null)]);
        IReadOnlyList<ObsResponse> responses =
        [
            new(true, new Dictionary<string, object?> { ["obsVersion"] = "31.0.0" }, null),
            new(true, null, null),
        ];
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .RequestBatchAsync(Channel, batch, Arg.Any<CancellationToken>())
            .Returns(Result.Success(responses));

        IActionResult result = await Build(control).RawRequestBatch(Channel, batch, default);

        await control.Received(1).RequestBatchAsync(Channel, batch, Arg.Any<CancellationToken>());
        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<IReadOnlyList<ObsResponse>> body = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<IReadOnlyList<ObsResponse>>>()
            .Subject;
        body.Data.Should().BeEquivalentTo(responses);
    }

    [Fact]
    public async Task CallVendor_forwards_vendor_name_request_type_and_data()
    {
        Dictionary<string, object?> data = new() { ["sourceName"] = "Webcam" };
        ObsResponse response = new(true, new Dictionary<string, object?> { ["ok"] = true }, null);
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .CallVendorAsync(
                Channel,
                "obs-websocket",
                "GetVersion",
                data,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(response));

        IActionResult result = await Build(control)
            .CallVendor(
                Channel,
                new ObsVendorRequest("obs-websocket", "GetVersion", data),
                default
            );

        await control
            .Received(1)
            .CallVendorAsync(
                Channel,
                "obs-websocket",
                "GetVersion",
                data,
                Arg.Any<CancellationToken>()
            );
        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        StatusResponseDto<ObsResponse> body = ok
            .Value.Should()
            .BeOfType<StatusResponseDto<ObsResponse>>()
            .Subject;
        body.Data.Should().BeEquivalentTo(response);
    }
}
