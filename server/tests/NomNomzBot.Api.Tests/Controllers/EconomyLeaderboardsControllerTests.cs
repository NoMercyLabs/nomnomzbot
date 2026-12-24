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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the leaderboards controller wires HTTP to <see cref="IEconomyLeaderboardService"/> (economy.md §5):
/// the ranking passes its <c>top</c> override through, the opt-out toggles the route viewer, and a malformed
/// channel id is rejected.
/// </summary>
public sealed class EconomyLeaderboardsControllerTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-000000000e01");
    private static readonly Guid Config = Guid.Parse("0192a000-0000-7000-8000-000000000e02");
    private static readonly Guid Viewer = Guid.Parse("0192a000-0000-7000-8000-000000000e03");
    private static readonly Guid Other = Guid.Parse("0192a000-0000-7000-8000-000000000e04");

    private static (
        EconomyLeaderboardsController Controller,
        IEconomyLeaderboardService Service
    ) Build(
        Guid? caller = null,
        bool callerMayManageOthers = false,
        bool callerMayReadConfigs = false
    )
    {
        IEconomyLeaderboardService service = Substitute.For<IEconomyLeaderboardService>();
        ICurrentUserService user = Substitute.For<ICurrentUserService>();
        Guid actingUser = caller ?? Viewer;
        user.UserId.Returns(actingUser.ToString());
        IActionAuthorizationService authorization = Substitute.For<IActionAuthorizationService>();
        authorization
            .AuthorizeActionAsync(
                actingUser,
                Channel,
                EconomyLeaderboardsController.ManageOthersConsentAction,
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(callerMayManageOthers));
        authorization
            .AuthorizeActionAsync(
                actingUser,
                Channel,
                "economy:leaderboards:config:read",
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(callerMayReadConfigs));
        return (new(service, authorization, user), service);
    }

    private static void SeedBoard(IEconomyLeaderboardService service, bool isPublic)
    {
        service
            .ListConfigsAsync(Channel, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<LeaderboardConfigDto>>([
                    new(
                        Config,
                        Channel,
                        null,
                        "balance",
                        "channel",
                        "alltime",
                        isPublic,
                        10,
                        DateTime.UnixEpoch,
                        DateTime.UnixEpoch
                    ),
                ])
            );
        service
            .GetRankingAsync(Channel, Config, Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<LeaderboardEntryDto>>([
                    new(1, Viewer, Guid.NewGuid(), "SecretSaver", 100),
                ])
            );
    }

    [Fact]
    public async Task A_private_ranking_reads_as_a_missing_one_for_a_viewer()
    {
        (EconomyLeaderboardsController controller, IEconomyLeaderboardService service) = Build();
        SeedBoard(service, isPublic: false);

        IActionResult result = await controller.GetRanking(
            Channel.ToString(),
            Config,
            null,
            default
        );

        result.Should().BeOfType<NotFoundObjectResult>();
    }

    [Fact]
    public async Task A_private_ranking_is_shown_to_a_moderator_who_may_read_the_boards()
    {
        (EconomyLeaderboardsController controller, IEconomyLeaderboardService service) = Build(
            callerMayReadConfigs: true
        );
        SeedBoard(service, isPublic: false);

        IActionResult result = await controller.GetRanking(
            Channel.ToString(),
            Config,
            null,
            default
        );

        result
            .Should()
            .BeOfType<OkObjectResult>()
            .Which.Value.Should()
            .BeOfType<StatusResponseDto<IReadOnlyList<LeaderboardEntryDto>>>()
            .Which.Data!.Select(entry => entry.DisplayName)
            .Should()
            .Equal("SecretSaver");
    }

    [Fact]
    public async Task GetRanking_passes_the_top_override_and_returns_ok()
    {
        (EconomyLeaderboardsController controller, IEconomyLeaderboardService service) = Build();
        SeedBoard(service, isPublic: true);
        service
            .GetRankingAsync(Channel, Config, 3, Arg.Any<CancellationToken>())
            .Returns(
                Result.Success<IReadOnlyList<LeaderboardEntryDto>>([
                    new(1, Viewer, Guid.NewGuid(), "top", 100),
                ])
            );

        IActionResult result = await controller.GetRanking(Channel.ToString(), Config, 3, default);

        result.Should().BeOfType<OkObjectResult>();
        await service.Received(1).GetRankingAsync(Channel, Config, 3, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetConsent_reads_the_calling_users_own_state()
    {
        (EconomyLeaderboardsController controller, IEconomyLeaderboardService service) = Build(
            caller: Other
        );
        service
            .GetConsentAsync(Channel, Other, Arg.Any<CancellationToken>())
            .Returns(Result.Success(new LeaderboardConsentDto(false)));

        IActionResult result = await controller.GetConsent(Channel.ToString(), default);

        result.Should().BeOfType<OkObjectResult>();
        await service.Received(1).GetConsentAsync(Channel, Other, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetConsent_rejects_a_malformed_channel_id()
    {
        (EconomyLeaderboardsController controller, _) = Build();

        IActionResult result = await controller.GetConsent("not-a-guid", default);

        result.Should().BeOfType<BadRequestObjectResult>();
    }

    [Fact]
    public async Task OptOut_toggles_the_route_viewer()
    {
        (EconomyLeaderboardsController controller, IEconomyLeaderboardService service) = Build();
        service
            .OptOutAsync(Channel, Viewer, Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        IActionResult result = await controller.OptOut(Channel.ToString(), Viewer, default);

        result.Should().BeOfType<OkObjectResult>();
        await service.Received(1).OptOutAsync(Channel, Viewer, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OptOut_of_another_viewer_is_refused_for_a_plain_viewer()
    {
        (EconomyLeaderboardsController controller, IEconomyLeaderboardService service) = Build(
            caller: Other
        );

        IActionResult result = await controller.OptOut(Channel.ToString(), Viewer, default);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        await service
            .DidNotReceive()
            .OptOutAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OptIn_of_another_viewer_is_refused_for_a_plain_viewer()
    {
        (EconomyLeaderboardsController controller, IEconomyLeaderboardService service) = Build(
            caller: Other
        );

        IActionResult result = await controller.OptIn(Channel.ToString(), Viewer, default);

        result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);
        await service
            .DidNotReceive()
            .OptInAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OptOut_of_another_viewer_is_allowed_for_a_leaderboard_manager()
    {
        (EconomyLeaderboardsController controller, IEconomyLeaderboardService service) = Build(
            caller: Other,
            callerMayManageOthers: true
        );
        service
            .OptOutAsync(Channel, Viewer, Arg.Any<CancellationToken>())
            .Returns(Result.Success());

        IActionResult result = await controller.OptOut(Channel.ToString(), Viewer, default);

        result.Should().BeOfType<OkObjectResult>();
        await service.Received(1).OptOutAsync(Channel, Viewer, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListConfigs_rejects_a_malformed_channel_id()
    {
        (EconomyLeaderboardsController controller, _) = Build();

        IActionResult result = await controller.ListConfigs("not-a-guid", default);

        result.Should().BeOfType<BadRequestObjectResult>();
    }
}
