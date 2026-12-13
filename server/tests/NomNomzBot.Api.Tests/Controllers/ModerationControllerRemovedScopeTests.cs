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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves a ban or unban request with the removed <c>all_moderated</c> scope is refused with a 400 and reaches
/// no Twitch ban or unban and no moderation service call, so no channel is touched outside the opt-in mass-ban path.
/// </summary>
public sealed class ModerationControllerRemovedScopeTests
{
    private readonly IModerationService _moderationService = Substitute.For<IModerationService>();
    private readonly ITwitchModerationApi _twitch = Substitute.For<ITwitchModerationApi>();
    private readonly IOperatorNetworkBanService _networkBan =
        Substitute.For<IOperatorNetworkBanService>();
    private readonly ModerationController _controller;

    public ModerationControllerRemovedScopeTests()
    {
        ICurrentUserService currentUser = Substitute.For<ICurrentUserService>();
        currentUser.UserId.Returns(Guid.NewGuid().ToString());

        _controller = new(
            _moderationService,
            _networkBan,
            Substitute.For<IViewerReportService>(),
            Substitute.For<IModerationQueueService>(),
            Substitute.For<ISharedBanService>(),
            Substitute.For<INetworkNukeService>(),
            Substitute.For<IModerationEscalationService>(),
            currentUser,
            ApiTestDbContext.New(),
            TimeProvider.System,
            _twitch,
            Substitute.For<ITemplateHelperValidator>(),
            Substitute.For<IModerationHistoryService>(),
            Substitute.For<IMassBanConsentService>(),
            [],
            Substitute.For<IShoutoutSuggestionService>(),
            Substitute.For<IEventBus>(),
            Substitute.For<IOwnNameSpamRemovalService>()
        );
    }

    [Fact]
    public async Task A_ban_with_the_all_moderated_scope_is_refused_and_bans_nowhere()
    {
        IActionResult result = await _controller.BanUser(
            Guid.NewGuid().ToString(),
            new("target-1", "spam", null, "all_moderated"),
            CancellationToken.None
        );

        result.Should().BeOfType<BadRequestObjectResult>();
        await AssertNothingBannedAsync();
    }

    [Fact]
    public async Task An_unban_with_the_all_moderated_scope_is_refused_and_unbans_nowhere()
    {
        IActionResult result = await _controller.UnbanUserScoped(
            Guid.NewGuid().ToString(),
            new("target-1", "all_moderated"),
            CancellationToken.None
        );

        result.Should().BeOfType<BadRequestObjectResult>();
        await AssertNothingBannedAsync();
    }

    private async Task AssertNothingBannedAsync()
    {
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .BanAsOperatorAsync(default, default!, default!, default, default);
        await _twitch
            .DidNotReceiveWithAnyArgs()
            .UnbanAsOperatorAsync(default, default!, default!, default);
        await _moderationService
            .DidNotReceiveWithAnyArgs()
            .BanAsync(default!, default, default!, default, default!, default);
        await _moderationService
            .DidNotReceiveWithAnyArgs()
            .UnbanAsync(default!, default, default!, default!, default);
    }
}
