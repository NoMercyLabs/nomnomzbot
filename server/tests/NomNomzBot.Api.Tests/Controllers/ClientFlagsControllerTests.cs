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
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Platform;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>The client-flags read answers exactly the allow-list, each key with its evaluated state.</summary>
public sealed class ClientFlagsControllerTests
{
    private static readonly Guid Channel = Guid.Parse("019f2d00-1111-7000-8000-000000000001");

    private static async Task<List<ClientFlagDto>> Read(bool answer)
    {
        IFeatureFlagService flags = Substitute.For<IFeatureFlagService>();
        flags
            .IsEnabledForAsync(Arg.Any<string>(), Channel, Arg.Any<CancellationToken>())
            .Returns(answer);
        IActionResult result = await new ClientFlagsController(flags).GetClientFlags(
            Channel,
            CancellationToken.None
        );
        return result
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<List<ClientFlagDto>>>()
            .Which.Data!;
    }

    [Fact]
    public async Task A_flag_service_that_answers_true_for_every_key_gives_exactly_the_allow_list()
    {
        List<ClientFlagDto> body = await Read(true);

        body.Should().Equal(new ClientFlagDto("visual-editor", true));
        body.Select(f => f.Key).Should().Equal(ClientVisibleFlags.Keys);
    }

    [Fact]
    public async Task A_flag_service_that_answers_false_gives_every_allow_list_key_off()
    {
        List<ClientFlagDto> body = await Read(false);

        body.Select(f => f.Key).Should().Equal(ClientVisibleFlags.Keys);
        body.Should().OnlyContain(f => !f.Enabled);
    }

    [Fact]
    public void The_route_needs_feature_read()
    {
        RequireActionAttribute? gate = typeof(ClientFlagsController)
            .GetMethod(nameof(ClientFlagsController.GetClientFlags))!
            .GetCustomAttribute<RequireActionAttribute>();

        gate.Should().NotBeNull();
        gate!.ActionKey.Should().Be("feature:read");
    }
}
