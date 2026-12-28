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
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Enums;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The voice-listener page's report call authenticates with the SAME <c>X-Overlay-Token</c> header mechanism
/// as <see cref="OverlayTicketControllerTests"/> — this proves it defers to
/// <see cref="IWidgetService.ResolveBroadcasterIdByOverlayTokenAsync"/> correctly: a missing header, and a
/// token that does not resolve to a channel, are both rejected BEFORE the report ever reaches
/// <see cref="IVoiceTriggerService"/>; a resolved token forwards the resolved channel id (never a client-sent
/// one) and the transcript through untouched.
/// </summary>
public sealed class VoiceTriggerReportControllerTests
{
    private static Api.Controllers.VoiceTriggerReportController Build(
        IWidgetService widgetService,
        IVoiceTriggerService triggers,
        string? tokenHeader,
        IVoiceListenerPresence? presence = null,
        ApiTestDbContext? db = null
    )
    {
        Api.Controllers.VoiceTriggerReportController controller = new(
            widgetService,
            triggers,
            presence ?? Substitute.For<IVoiceListenerPresence>(),
            db ?? ApiTestDbContext.New()
        )
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
        if (tokenHeader != null)
            controller.Request.Headers["X-Overlay-Token"] = tokenHeader;
        return controller;
    }

    [Fact]
    public async Task Only_a_valid_listener_token_marks_its_channel_as_open()
    {
        Guid channel = Guid.NewGuid();
        IWidgetService widgetService = Substitute.For<IWidgetService>();
        widgetService
            .ResolveBroadcasterIdByOverlayTokenAsync("good", Arg.Any<CancellationToken>())
            .Returns(channel);
        IVoiceTriggerService triggers = Substitute.For<IVoiceTriggerService>();
        IVoiceListenerPresence presence = Substitute.For<IVoiceListenerPresence>();

        IActionResult refused = await Build(widgetService, triggers, "stale", presence)
            .ReportAlive(CancellationToken.None);
        IActionResult accepted = await Build(widgetService, triggers, "good", presence)
            .ReportAlive(CancellationToken.None);

        refused.Should().BeOfType<UnauthorizedResult>();
        accepted.Should().BeOfType<NoContentResult>();
        presence.Received(1).Seen(Arg.Any<Guid>());
        presence.Received(1).Seen(channel);
    }

    [Fact]
    public async Task A_listener_of_a_linked_channel_shows_as_open_on_the_main_channel()
    {
        Guid owner = Guid.CreateVersion7();
        Guid main = Guid.CreateVersion7();
        Guid kick = Guid.CreateVersion7();
        await using ApiTestDbContext db = ApiTestDbContext.New();
        foreach (
            (Guid id, string provider) in new[]
            {
                (main, AuthEnums.Platform.Twitch),
                (kick, AuthEnums.Platform.Kick),
            }
        )
            db.Channels.Add(
                new()
                {
                    Id = id,
                    OwnerUserId = owner,
                    Name = provider,
                    NameNormalized = provider,
                    Provider = provider,
                    ExternalChannelId = id.ToString("N")[^12..],
                }
            );
        await db.SaveChangesAsync();
        IWidgetService widgetService = Substitute.For<IWidgetService>();
        widgetService
            .ResolveBroadcasterIdByOverlayTokenAsync("kick-token", Arg.Any<CancellationToken>())
            .Returns(kick);
        IVoiceListenerPresence presence = Substitute.For<IVoiceListenerPresence>();

        await Build(
                widgetService,
                Substitute.For<IVoiceTriggerService>(),
                "kick-token",
                presence,
                db
            )
            .ReportAlive(CancellationToken.None);

        presence.Received(1).Seen(Arg.Any<Guid>());
        presence.Received(1).Seen(main);
    }

    [Fact]
    public async Task A_missing_token_header_never_reaches_the_trigger_service()
    {
        IWidgetService widgetService = Substitute.For<IWidgetService>();
        IVoiceTriggerService triggers = Substitute.For<IVoiceTriggerService>();
        Api.Controllers.VoiceTriggerReportController controller = Build(
            widgetService,
            triggers,
            tokenHeader: null
        );

        IActionResult result = await controller.Report(
            new() { Transcript = "technically" },
            CancellationToken.None
        );

        result.Should().BeOfType<UnauthorizedResult>();
        await triggers
            .DidNotReceiveWithAnyArgs()
            .ReportAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_unresolvable_token_is_rejected()
    {
        IWidgetService widgetService = Substitute.For<IWidgetService>();
        widgetService
            .ResolveBroadcasterIdByOverlayTokenAsync("bad-token", Arg.Any<CancellationToken>())
            .Returns((Guid?)null);
        IVoiceTriggerService triggers = Substitute.For<IVoiceTriggerService>();
        Api.Controllers.VoiceTriggerReportController controller = Build(
            widgetService,
            triggers,
            "bad-token"
        );

        IActionResult result = await controller.Report(
            new() { Transcript = "technically" },
            CancellationToken.None
        );

        result.Should().BeOfType<UnauthorizedResult>();
        await triggers
            .DidNotReceiveWithAnyArgs()
            .ReportAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_resolved_token_reports_using_the_RESOLVED_channel_not_a_client_supplied_one()
    {
        Guid resolvedChannel = Guid.NewGuid();
        IWidgetService widgetService = Substitute.For<IWidgetService>();
        widgetService
            .ResolveBroadcasterIdByOverlayTokenAsync("good-token", Arg.Any<CancellationToken>())
            .Returns(resolvedChannel);
        IVoiceTriggerService triggers = Substitute.For<IVoiceTriggerService>();
        triggers
            .ReportAsync(resolvedChannel, "well technically", Arg.Any<CancellationToken>())
            .Returns(Result.Success(new VoiceTriggerReportResultDto(true, "technically", 5)));

        Api.Controllers.VoiceTriggerReportController controller = Build(
            widgetService,
            triggers,
            "good-token"
        );

        IActionResult result = await controller.Report(
            new() { Transcript = "well technically" },
            CancellationToken.None
        );

        OkObjectResult ok = result.Should().BeOfType<OkObjectResult>().Subject;
        VoiceTriggerReportResultDto value = ok
            .Value.Should()
            .BeOfType<VoiceTriggerReportResultDto>()
            .Subject;
        value.Fired.Should().BeTrue();
        value.NewCount.Should().Be(5);
        await triggers
            .Received(1)
            .ReportAsync(resolvedChannel, "well technically", Arg.Any<CancellationToken>());
    }
}
