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
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Moderation.SpamDefense;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves a channel's manager can read the platform spam-defense defaults, so the settings page can offer
/// Reset to defaults, and that the read is the platform scope and never the channel's own saved policy.
/// </summary>
public sealed class SpamDefenseDefaultsReadTests
{
    private readonly ISpamDefenseService _spamDefense = Substitute.For<ISpamDefenseService>();

    [Fact]
    public async Task The_channel_defaults_read_returns_the_platform_scope_policy()
    {
        SpamDefensePolicyDto platform = new(new SpamDefenseSettings(), [], [], null, false);
        _spamDefense
            .GetPolicyAsync(SpamDefenseService.PlatformDefaultsScope, Arg.Any<CancellationToken>())
            .Returns(platform);
        SpamDefenseController controller = new(
            _spamDefense,
            Substitute.For<ICurrentUserService>(),
            Substitute.For<ILockdownService>(),
            Substitute.For<IEventBus>()
        );

        IActionResult result = await controller.GetDefaults(
            Guid.CreateVersion7().ToString(),
            CancellationToken.None
        );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should()
            .BeOfType<StatusResponseDto<SpamDefensePolicyDto>>()
            .Which.Data.Should()
            .BeSameAs(platform);
        await _spamDefense
            .DidNotReceive()
            .GetPolicyAsync(
                Arg.Is<Guid>(g => g != SpamDefenseService.PlatformDefaultsScope),
                Arg.Any<CancellationToken>()
            );
    }
}
