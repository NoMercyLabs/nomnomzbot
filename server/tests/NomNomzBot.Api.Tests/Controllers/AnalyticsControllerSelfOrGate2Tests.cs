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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.Authorization;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the viewer-analytics routes enforce self-or-Gate-2 (analytics.md §5: <c>analytics:viewer:read</c>,
/// self-or-Gate-2) in the action body: a foreign caller without the key is denied and the service is NEVER
/// invoked; the viewer themselves and a manager holding the key both reach the service.
/// </summary>
public sealed class AnalyticsControllerSelfOrGate2Tests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000e11");
    private static readonly Guid Caller = Guid.Parse("0192a000-0000-7000-8000-000000000e12");
    private static readonly Guid OtherViewer = Guid.Parse("0192a000-0000-7000-8000-000000000e13");

    private sealed record Fixture(
        AnalyticsController Controller,
        IViewerAnalyticsService Viewers,
        IActionAuthorizationService Gate2
    );

    private static Fixture Build(bool gate2Allows)
    {
        IChannelAnalyticsService channelAnalytics = Substitute.For<IChannelAnalyticsService>();
        IViewerAnalyticsService viewerAnalytics = Substitute.For<IViewerAnalyticsService>();
        viewerAnalytics
            .SetAnalyticsOptOutAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success());

        IActionAuthorizationService gate2 = Substitute.For<IActionAuthorizationService>();
        gate2
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(gate2Allows));

        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(Caller.ToString());

        AnalyticsController controller = new(
            channelAnalytics,
            viewerAnalytics,
            Substitute.For<IYouTubeAnalyticsService>(),
            gate2,
            currentUser
        );
        return new(controller, viewerAnalytics, gate2);
    }

    [Fact]
    public async Task OptOut_for_another_viewer_without_the_key_is_denied_and_writes_nothing()
    {
        Fixture f = Build(gate2Allows: false);

        IActionResult result = await f.Controller.SetViewerOptOut(
            Channel,
            OtherViewer,
            new(true),
            CancellationToken.None
        );

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        await f
            .Viewers.DidNotReceive()
            .SetAnalyticsOptOutAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task OptOut_for_yourself_writes_without_any_gate2_check()
    {
        Fixture f = Build(gate2Allows: false);

        IActionResult result = await f.Controller.SetViewerOptOut(
            Channel,
            Caller,
            new(true),
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        await f
            .Viewers.Received(1)
            .SetAnalyticsOptOutAsync(Channel, Caller, true, Arg.Any<CancellationToken>());
        await f
            .Gate2.DidNotReceive()
            .AuthorizeActionAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task OptOut_for_another_viewer_with_the_key_writes_through_gate2()
    {
        Fixture f = Build(gate2Allows: true);

        IActionResult result = await f.Controller.SetViewerOptOut(
            Channel,
            OtherViewer,
            new(true),
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        await f
            .Gate2.Received(1)
            .AuthorizeActionAsync(
                Caller,
                Channel,
                "analytics:viewer:read",
                Arg.Any<CancellationToken>()
            );
        await f
            .Viewers.Received(1)
            .SetAnalyticsOptOutAsync(Channel, OtherViewer, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_manager_cannot_turn_tracking_back_on_for_a_viewer()
    {
        Fixture f = Build(gate2Allows: true);

        IActionResult result = await f.Controller.SetViewerOptOut(
            Channel,
            OtherViewer,
            new(false),
            CancellationToken.None
        );

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        await f
            .Viewers.DidNotReceive()
            .SetAnalyticsOptOutAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<bool>(),
                Arg.Any<CancellationToken>()
            );
    }
}
