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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;
using NomNomzBot.Infrastructure.Tts.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>
/// An approved line is spoken once and its points are gone, so it is approved only when a TTS page can speak it.
/// Rejecting needs no page: the viewer gets the points back.
/// </summary>
public sealed class TtsReviewActionTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000c0a8");
    private static readonly Guid Line = Guid.Parse("0192d000-0000-7000-8000-00000000c0a9");

    [Theory]
    [InlineData("approve", true, 1, 0)]
    [InlineData("approve", false, 0, 0)]
    [InlineData("reject", false, 0, 1)]
    public async Task A_line_is_approved_only_with_an_open_TTS_page_and_can_always_be_rejected(
        string decision,
        bool isPageOpen,
        int approved,
        int rejected
    )
    {
        ITtsDispatchService speech = Substitute.For<ITtsDispatchService>();
        speech
            .FindHeldLineAsync(Channel, new TtsHeldLineQuery(), Arg.Any<CancellationToken>())
            .Returns(Result.Success(new TtsHeldLine(Line, "Alice")));
        speech
            .ApproveAsync(Channel, Line, SystemModerator.Id, Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        speech
            .RejectAsync(Channel, Line, SystemModerator.Id, Arg.Any<CancellationToken>())
            .Returns(Result.Success());
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsTtsSourceConnected(Channel).Returns(isPageOpen);
        TtsReviewAction action = new(
            speech,
            Substitute.For<IPipelinePersonService>(),
            Substitute.For<IUserService>(),
            presence,
            Substitute.For<IChannelRegistry>()
        );

        ActionResult result = await action.ExecuteAsync(
            new PipelineExecutionContext
            {
                BroadcasterId = Channel,
                TriggeredByUserId = "",
                TriggeredByDisplayName = "",
                MessageId = "",
                RawMessage = "",
            },
            new ActionDefinition
            {
                Type = "tts_review",
                Parameters = new() { ["decision"] = JsonSerializer.SerializeToElement(decision) },
            }
        );

        result.Succeeded.Should().Be(approved + rejected == 1);
        await speech
            .Received(approved)
            .ApproveAsync(Channel, Line, SystemModerator.Id, Arg.Any<CancellationToken>());
        await speech
            .Received(rejected)
            .RejectAsync(Channel, Line, SystemModerator.Id, Arg.Any<CancellationToken>());
    }
}
