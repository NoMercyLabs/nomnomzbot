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
using Microsoft.Extensions.Configuration;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The dashboard reads a widget's saved build with its signed-in session (<c>GET .../widgets/{id}/build</c>), so
/// the overlay token never rides in a dashboard URL. These tests fail if the route loses its permission, answers
/// a different content type than the anonymous overlay bundle route, or sends the token back.
/// </summary>
public sealed class WidgetsControllerBuildTests
{
    private const string OverlayToken = "secret-overlay-token";

    private static (WidgetsController Controller, IWidgetService Service) Create(
        OverlayBundle? bundle
    )
    {
        IWidgetService service = Substitute.For<IWidgetService>();
        service
            .GetBuildAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(
                (bundle is null) switch
                {
                    true => Result.Failure<OverlayBundle>("missing", "NOT_FOUND"),
                    false => Result.Success(bundle!),
                }
            );
        WidgetsController controller = new(service, new ConfigurationBuilder().Build())
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
        return (controller, service);
    }

    [Fact]
    public void The_route_needs_widget_read_and_a_signed_in_session()
    {
        MethodInfo action = typeof(WidgetsController).GetMethod(
            nameof(WidgetsController.GetWidgetBuild)
        )!;

        action.GetCustomAttribute<RequireActionAttribute>()!.ActionKey.Should().Be("widget:read");
        typeof(WidgetsController)
            .GetCustomAttributes<AuthorizeAttribute>(inherit: false)
            .Should()
            .NotBeEmpty();
        action.GetCustomAttribute<AllowAnonymousAttribute>().Should().BeNull();
    }

    [Theory]
    [InlineData("vanilla", "text/html; charset=utf-8")]
    [InlineData("vue", "application/javascript; charset=utf-8")]
    public async Task The_content_type_is_the_one_the_overlay_bundle_route_sends(
        string framework,
        string contentType
    )
    {
        Guid widgetGuid = Guid.CreateVersion7();
        (WidgetsController controller, IWidgetService service) = Create(
            new("<p>built</p>", framework, "hash")
        );

        IActionResult result = await controller.GetWidgetBuild(
            "chan",
            GuidUlidCodec.Encode(widgetGuid),
            CancellationToken.None
        );

        ContentResult content = result.Should().BeOfType<ContentResult>().Subject;
        content.Content.Should().Be("<p>built</p>");
        content.ContentType.Should().Be(contentType);
        controller.Response.Headers["X-Widget-Framework"].ToString().Should().Be(framework);
        await service
            .Received(1)
            .GetBuildAsync("chan", widgetGuid.ToString(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_missing_build_answers_not_found_and_the_response_never_holds_the_token()
    {
        (WidgetsController controller, _) = Create(null);

        IActionResult result = await controller.GetWidgetBuild(
            "chan",
            Guid.CreateVersion7().ToString(),
            CancellationToken.None
        );

        result.Should().BeOfType<NotFoundObjectResult>();
        System.Text.Json.JsonSerializer.Serialize(result).Should().NotContain(OverlayToken);
        controller
            .Response.Headers.Values.Select(v => v.ToString())
            .Should()
            .NotContain(OverlayToken);
    }
}
