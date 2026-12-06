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
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.Platform.Services;
using NomNomzBot.Infrastructure.DevPlatform;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// <c>GET api/v1/test-events</c> returns the whole test-event library, behind the same two gates as the code-script
/// routes: the <c>code:script:author</c> action and the <c>custom_code</c> channel feature.
/// </summary>
public sealed class TestEventsControllerTests
{
    private static TestEventsController Build(bool featureEnabled)
    {
        IFeatureService features = Substitute.For<IFeatureService>();
        features
            .IsFeatureEnabledAsync(Arg.Any<string>(), "custom_code", Arg.Any<CancellationToken>())
            .Returns(featureEnabled);
        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(Guid.NewGuid());
        return new(new TestEventLibrary(new EventCatalog()), features, tenant);
    }

    [Fact]
    public async Task The_list_holds_every_event_with_category_platform_and_variants()
    {
        TestEventsController controller = Build(featureEnabled: true);

        IActionResult result = await controller.List(default);

        IReadOnlyList<TestEventEntryDto> entries = result
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<IReadOnlyList<TestEventEntryDto>>>()
            .Which.Data!;
        entries.Should().HaveCountGreaterThan(100);
        entries
            .Should()
            .OnlyContain(e => e.Category != "" && e.Platform != "" && e.Variants.Count >= 1);
        entries.Select(e => e.EventType).Should().OnlyHaveUniqueItems();
        TestEventEntryDto raid = entries.Single(e => e.EventType == "stream.raid");
        raid.Category.Should().Be("stream");
        raid.Platform.Should().Be("twitch");
        raid.Variants.Select(v => v.Id).Should().Contain(["default", "viewers_1", "viewers_500"]);
    }

    [Fact]
    public async Task A_channel_without_custom_code_gets_no_events()
    {
        TestEventsController controller = Build(featureEnabled: false);

        IActionResult result = await controller.List(default);

        result.Should().NotBeOfType<OkObjectResult>();
    }

    [Fact]
    public void The_route_needs_a_signed_in_author_like_the_code_script_routes()
    {
        typeof(TestEventsController)
            .GetCustomAttribute<RequireActionAttribute>()!
            .ActionKey.Should()
            .Be(
                typeof(CodeScriptsController)
                    .GetCustomAttribute<RequireActionAttribute>()!
                    .ActionKey
            )
            .And.Be("code:script:author");
        typeof(TestEventsController)
            .GetCustomAttributes<AuthorizeAttribute>(inherit: false)
            .Should()
            .Contain(a => a.GetType() == typeof(AuthorizeAttribute));
    }
}
