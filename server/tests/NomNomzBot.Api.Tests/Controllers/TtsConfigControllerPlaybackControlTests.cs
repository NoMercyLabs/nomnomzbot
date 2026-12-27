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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Tts.Services;
using NomNomzBot.Application.Widgets.Services;
using NSubstitute;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// <c>POST /channels/{id}/tts/playback/{skip|clear|pause|resume}</c> hands the matching command to the
/// channel's one audio page (<see cref="IWidgetNotifier.TtsQueueControlAsync"/>) — the overlay SDK owns the
/// live playback queue client-side, so the server's part is routing the right command to the right channel.
/// </summary>
public sealed class TtsConfigControllerPlaybackControlTests
{
    private static readonly Guid Broadcaster = Guid.CreateVersion7();
    private static readonly TtsQueueClear Clear = new(Guid.CreateVersion7(), Broadcaster, [7]);

    private static (
        TtsConfigController Controller,
        IWidgetNotifier Notifier,
        ITtsClearedQueueRefund Refund
    ) Build()
    {
        IWidgetNotifier notifier = Substitute.For<IWidgetNotifier>();
        ITtsClearedQueueRefund refund = Substitute.For<ITtsClearedQueueRefund>();
        refund.Begin(Broadcaster).Returns(Clear);
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.GetTtsTarget(Broadcaster).Returns("tts-page");
        TtsConfigController controller = new(
            Substitute.For<ITtsConfigService>(),
            Substitute.For<ITtsLexiconService>(),
            Substitute.For<IApplicationDbContext>(),
            Substitute.For<ICurrentUserService>(),
            Substitute.For<IWidgetService>(),
            Substitute.For<ITtsDispatchService>(),
            new TtsPlaybackControlAdapter(notifier, refund, presence)
        );
        return (controller, notifier, refund);
    }

    [Theory]
    [InlineData("skip")]
    [InlineData("pause")]
    [InlineData("resume")]
    public async Task Only_a_clear_refunds_the_paid_lines_that_never_played(string action)
    {
        (TtsConfigController controller, _, ITtsClearedQueueRefund refund) = Build();

        IActionResult result = action switch
        {
            "skip" => await controller.SkipPlayback(Broadcaster.ToString(), CancellationToken.None),
            "pause" => await controller.PausePlayback(
                Broadcaster.ToString(),
                CancellationToken.None
            ),
            _ => await controller.ResumePlayback(Broadcaster.ToString(), CancellationToken.None),
        };

        result.Should().BeOfType<OkObjectResult>();
        await refund.DidNotReceiveWithAnyArgs().FinishAsync(default!, default);
    }

    [Fact]
    public async Task A_clear_refunds_the_paid_lines_of_that_channel_once()
    {
        (TtsConfigController controller, IWidgetNotifier notifier, ITtsClearedQueueRefund refund) =
            Build();

        IActionResult result = await controller.ClearPlayback(
            Broadcaster.ToString(),
            CancellationToken.None
        );

        result.Should().BeOfType<OkObjectResult>();
        await notifier
            .Received(1)
            .TtsQueueControlAsync(
                Broadcaster.ToString(),
                "clear",
                Clear.Id,
                Arg.Any<CancellationToken>()
            );
        await refund.Received(1).FinishAsync(Clear, pageIsOpen: true);
    }

    [Theory]
    [InlineData("skip")]
    [InlineData("clear")]
    [InlineData("pause")]
    [InlineData("resume")]
    public async Task Each_playback_action_pushes_its_own_command_to_the_audio_page(string action)
    {
        (TtsConfigController controller, IWidgetNotifier notifier, _) = Build();

        IActionResult result = action switch
        {
            "skip" => await controller.SkipPlayback(Broadcaster.ToString(), CancellationToken.None),
            "clear" => await controller.ClearPlayback(
                Broadcaster.ToString(),
                CancellationToken.None
            ),
            "pause" => await controller.PausePlayback(
                Broadcaster.ToString(),
                CancellationToken.None
            ),
            _ => await controller.ResumePlayback(Broadcaster.ToString(), CancellationToken.None),
        };

        result.Should().BeOfType<OkObjectResult>();
        await notifier
            .Received(1)
            .TtsQueueControlAsync(
                Broadcaster.ToString(),
                action,
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            );
    }

    [Fact]
    public async Task An_invalid_channel_id_is_rejected_before_touching_the_notifier()
    {
        (TtsConfigController controller, IWidgetNotifier notifier, _) = Build();

        IActionResult result = await controller.SkipPlayback("not-a-guid", CancellationToken.None);

        result.Should().BeOfType<BadRequestObjectResult>();
        await notifier
            .DidNotReceive()
            .TtsQueueControlAsync(
                Arg.Any<string>(),
                Arg.Any<string>(),
                Arg.Any<Guid?>(),
                Arg.Any<CancellationToken>()
            );
    }
}
