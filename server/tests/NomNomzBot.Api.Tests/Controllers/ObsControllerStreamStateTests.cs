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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Application.Obs.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The dashboard's on-stream warning: the stream-state read reports what OBS says, and Send to stream runs the
/// Studio Mode transition only when asked, then reports the new state.
/// </summary>
public sealed class ObsControllerStreamStateTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000f7e4");

    private static ObsController Build(IObsControlService control) =>
        new(
            Substitute.For<IObsConnectionService>(),
            control,
            Substitute.For<IObsBridgeRegistry>(),
            Substitute.For<IConfiguration>()
        );

    [Fact]
    public async Task GetOverlayStreamState_reports_the_state_and_never_runs_the_transition()
    {
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .IsSourceOnStreamAsync(Channel, "Src", Arg.Any<CancellationToken>())
            .Returns(Result.Success(ObsSourceStreamState.PreviewOnly));

        IActionResult result = await Build(control).GetOverlayStreamState(Channel, "Src", default);

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ((StatusResponseDto<ObsSourceStreamState>)ok.Value!)
            .Data.Should()
            .Be(ObsSourceStreamState.PreviewOnly);
        await control
            .DidNotReceive()
            .TriggerStudioTransitionAsync(
                Arg.Any<Guid>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task SendOverlayToStream_runs_the_transition_then_reports_the_new_state()
    {
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .TriggerStudioTransitionAsync(Channel, null, Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        control
            .IsSourceOnStreamAsync(Channel, "Src", Arg.Any<CancellationToken>())
            .Returns(Result.Success(ObsSourceStreamState.OnStream));

        IActionResult result = await Build(control)
            .SendOverlayToStream(Channel, new ObsSendToStreamRequest("Src"), default);

        await control
            .Received(1)
            .TriggerStudioTransitionAsync(Channel, null, Arg.Any<CancellationToken>());
        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ((StatusResponseDto<ObsSourceStreamState>)ok.Value!)
            .Data.Should()
            .Be(ObsSourceStreamState.OnStream);
    }

    [Fact]
    public async Task SendOverlayToStream_surfaces_a_failed_transition_and_does_not_read_the_state()
    {
        IObsControlService control = Substitute.For<IObsControlService>();
        control
            .TriggerStudioTransitionAsync(Channel, null, Arg.Any<CancellationToken>())
            .Returns(Result.Failure("OBS rejected the request.", "OBS_ERROR"));

        IActionResult result = await Build(control)
            .SendOverlayToStream(Channel, new ObsSendToStreamRequest("Src"), default);

        result.Should().NotBeOfType<OkObjectResult>();
        await control
            .DidNotReceive()
            .IsSourceOnStreamAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }
}
