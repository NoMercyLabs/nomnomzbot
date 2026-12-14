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

using System.Net;
using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NomNomzBot.Api.Controllers;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Dashboard.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// A route that answers a script, a page or a calendar still answers its refusals as JSON with their own status.
/// A [Produces] filter without JSON forces the refusal into the success type, and the caller gets a bare 406.
/// </summary>
public sealed class NonJsonRouteErrorStatusTests
{
    [Fact]
    public void No_action_forces_its_json_refusals_into_another_content_type()
    {
        List<string> forced =
        [
            .. typeof(BaseController)
                .Assembly.GetTypes()
                .Where(type => type.IsAssignableTo(typeof(ControllerBase)))
                .SelectMany(type =>
                    type.GetMethods(
                        BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                    )
                )
                .Where(method =>
                    method
                        .GetCustomAttributes<ProducesAttribute>()
                        .Any(produces => !produces.ContentTypes.Contains("application/json"))
                )
                .Select(method => $"{method.DeclaringType!.Name}.{method.Name}"),
        ];

        forced.Should().BeEmpty();
    }

    [Fact]
    public async Task A_missing_overlay_bundle_answers_404_in_json_through_the_real_pipeline()
    {
        IWidgetService widgets = Substitute.For<IWidgetService>();
        widgets
            .GetOverlayBundleAsync("token", "w1", Arg.Any<CancellationToken>())
            .Returns(Result.Failure<OverlayBundle>("No build yet.", "NOT_FOUND"));

        using IHost host = await new HostBuilder()
            .ConfigureWebHost(webHost =>
                webHost
                    .UseTestServer()
                    .ConfigureServices(services =>
                    {
                        services.AddRouting();
                        services
                            .AddControllers()
                            .AddApplicationPart(typeof(OverlayController).Assembly);
                        services.AddApiVersioning().AddMvc();
                        services.AddSingleton(widgets);
                        services.AddSingleton(Substitute.For<IStreamStatsService>());
                        services.AddSingleton(Substitute.For<ITemplateResolver>());
                    })
                    .Configure(app =>
                    {
                        app.UseRouting();
                        app.UseEndpoints(endpoints => endpoints.MapControllers());
                    })
            )
            .StartAsync();

        HttpResponseMessage response = await host.GetTestClient()
            .GetAsync("/api/v1/overlay/bundle/w1?token=token");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/json");
    }
}
