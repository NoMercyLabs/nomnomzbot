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

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers.V1;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Platform.Events;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// Proves the mod-log actor of a ban is the real operator under act-as (the token subject is the impersonated
/// user), and that a normal principal still names itself.
/// </summary>
public sealed class ModerationControllerAuditActorTests
{
    private static async Task<string?> BanAndCaptureActorAsync(
        Guid subjectId,
        ImpersonationContext? impersonation
    )
    {
        await using ApiTestDbContext db = ApiTestDbContext.New();
        IModerationService moderation = Substitute.For<IModerationService>();
        string? captured = null;
        moderation
            .BanAsync(
                Arg.Any<string>(),
                Arg.Any<Guid>(),
                Arg.Any<string>(),
                Arg.Any<string?>(),
                Arg.Do<string?>(actor => captured = actor),
                Arg.Any<CancellationToken>()
            )
            .Returns(
                Result.Failure<ModerationActionResult>("stop here", "VALIDATION_FAILED")
            );

        ICurrentUserService user = Substitute.For<ICurrentUserService>();
        user.UserId.Returns(subjectId.ToString());
        user.Impersonation.Returns(impersonation);

        ModerationController controller = new(
            moderation,
            Substitute.For<IOperatorNetworkBanService>(),
            Substitute.For<IViewerReportService>(),
            Substitute.For<IModerationQueueService>(),
            Substitute.For<ISharedBanService>(),
            Substitute.For<INetworkNukeService>(),
            Substitute.For<IModerationEscalationService>(),
            user,
            db,
            TimeProvider.System,
            Substitute.For<ITwitchModerationApi>(),
            Substitute.For<ITemplateHelperValidator>(),
            Substitute.For<IModerationHistoryService>(),
            Substitute.For<IMassBanConsentService>(),
            [],
            Substitute.For<IShoutoutSuggestionService>(),
            Substitute.For<IEventBus>(),
            Substitute.For<IOwnNameSpamRemovalService>()
        )
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(
                        new ClaimsIdentity(
                            [new Claim(ClaimTypes.NameIdentifier, subjectId.ToString())],
                            "test"
                        )
                    ),
                },
            },
        };

        await controller.BanUser(
            Guid.NewGuid().ToString(),
            new BanUserRequest("123", "spam"),
            CancellationToken.None
        );
        return captured;
    }

    [Fact]
    public async Task Act_as_ban_names_the_operator_not_the_impersonated_subject()
    {
        Guid subject = Guid.NewGuid();
        Guid operatorId = Guid.NewGuid();

        string? actor = await BanAndCaptureActorAsync(
            subject,
            new ImpersonationContext(operatorId, subject, Guid.NewGuid())
        );

        Assert.Equal(operatorId.ToString(), actor);
    }

    [Fact]
    public async Task Normal_ban_names_the_signed_in_user()
    {
        Guid subject = Guid.NewGuid();

        string? actor = await BanAndCaptureActorAsync(subject, null);

        Assert.Equal(subject.ToString(), actor);
    }
}
