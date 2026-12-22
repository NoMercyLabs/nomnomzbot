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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves an act-as (impersonation) session cannot start a mass ban or a nuke: it gets a 403 and the service is
/// never called, while a normal signed-in user still reaches the service.
/// </summary>
public sealed class ModerationControllerImpersonationLimitsTests
{
    private static readonly MassBanRequest MassBanBody = new(
        [new MassBanTargetDto("123", "bot")],
        null,
        null,
        1
    );

    private static readonly NetworkNukeRequest NukeBody = new()
    {
        TargetTwitchUserId = "123",
        ConfirmationId = Guid.NewGuid(),
    };

    private static ICurrentUserService User(bool actAs)
    {
        ICurrentUserService user = Substitute.For<ICurrentUserService>();
        user.UserId.Returns(Guid.NewGuid().ToString());
        user.Username.Returns("mod");
        user.Impersonation.Returns(
            actAs ? new ImpersonationContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()) : null
        );
        return user;
    }

    private static ModerationController Build(
        ApiTestDbContext db,
        ICurrentUserService user,
        IMassBanConsentService massBan,
        INetworkNukeService nuke
    ) =>
        new(
            Substitute.For<IModerationService>(),
            Substitute.For<IOperatorNetworkBanService>(),
            Substitute.For<IViewerReportService>(),
            Substitute.For<IModerationQueueService>(),
            Substitute.For<ISharedBanService>(),
            nuke,
            Substitute.For<IModerationEscalationService>(),
            user,
            db,
            TimeProvider.System,
            Substitute.For<ITwitchModerationApi>(),
            Substitute.For<ITemplateHelperValidator>(),
            Substitute.For<IModerationHistoryService>(),
            massBan,
            [],
            Substitute.For<IShoutoutSuggestionService>(),
            Substitute.For<IEventBus>(),
            Substitute.For<IOwnNameSpamRemovalService>()
        );

    private static void ShouldBeActAsRefusal(IActionResult result)
    {
        ObjectResult refused = result.Should().BeOfType<ObjectResult>().Subject;
        refused.StatusCode.Should().Be(403);
        refused
            .Value.Should()
            .BeOfType<StatusResponseDto<object>>()
            .Subject.Code.Should()
            .Be("ACT_AS_NOT_ALLOWED");
    }

    [Fact]
    public async Task Act_as_cannot_start_a_mass_ban()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        IMassBanConsentService massBan = Substitute.For<IMassBanConsentService>();
        ModerationController controller = Build(
            db,
            User(true),
            massBan,
            Substitute.For<INetworkNukeService>()
        );

        IActionResult result = await controller.MassBan(
            Guid.NewGuid().ToString(),
            MassBanBody,
            CancellationToken.None
        );

        ShouldBeActAsRefusal(result);
        massBan.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Act_as_cannot_start_a_nuke()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        INetworkNukeService nuke = Substitute.For<INetworkNukeService>();
        ModerationController controller = Build(
            db,
            User(true),
            Substitute.For<IMassBanConsentService>(),
            nuke
        );

        IActionResult result = await controller.Nuke(
            Guid.NewGuid().ToString(),
            NukeBody,
            CancellationToken.None
        );
        IActionResult confirm = await controller.ConfirmNuke(
            Guid.NewGuid().ToString(),
            new() { TargetTwitchUserId = "123" },
            CancellationToken.None
        );

        ShouldBeActAsRefusal(result);
        ShouldBeActAsRefusal(confirm);
        nuke.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task A_normal_user_still_reaches_the_mass_ban_and_nuke_services()
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        IMassBanConsentService massBan = Substitute.For<IMassBanConsentService>();
        massBan
            .RequestConfirmedAsync(
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<IReadOnlyList<MassBanTarget>>(),
                Arg.Any<MassBanScope>(),
                Arg.Any<int?>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Success(new MassBanSweepResult([])));
        INetworkNukeService nuke = Substitute.For<INetworkNukeService>();
        nuke.NukeAsync(
                Arg.Any<Guid>(),
                Arg.Any<Guid>(),
                Arg.Any<NetworkNukeRequest>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Result.Failure<NetworkNukeBatchDto>("not under test"));
        ModerationController controller = Build(db, User(false), massBan, nuke);

        await controller.MassBan(Guid.NewGuid().ToString(), MassBanBody, CancellationToken.None);
        await controller.Nuke(Guid.NewGuid().ToString(), NukeBody, CancellationToken.None);

        massBan.ReceivedCalls().Should().NotBeEmpty();
        nuke.ReceivedCalls().Should().NotBeEmpty();
    }
}
