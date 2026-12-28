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
using NomNomzBot.Application.Contracts.Tts;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Tts.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Tts;

/// <summary>
/// A clear refunds the paid lines it drops, so the step may only send it when a TTS page is there to drop them.
/// </summary>
public sealed class TtsPlaybackActionTests
{
    private static readonly Guid Channel = Guid.Parse("0192d000-0000-7000-8000-00000000c0a7");

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task A_clear_is_sent_only_when_a_TTS_page_is_open(bool isPageOpen, int sent)
    {
        ITtsPlaybackControl playback = Substitute.For<ITtsPlaybackControl>();
        IOverlayPresenceRegistry presence = Substitute.For<IOverlayPresenceRegistry>();
        presence.IsTtsSourceConnected(Channel).Returns(isPageOpen);
        TtsPlaybackAction action = new(playback, presence, Substitute.For<IChannelRegistry>());

        ActionResult result = await action.ExecuteAsync(
            new PipelineExecutionContext
            {
                BroadcasterId = Channel,
                TriggeredByUserId = "1",
                TriggeredByDisplayName = "mod",
                MessageId = "m1",
                RawMessage = "!cleartts",
            },
            new ActionDefinition
            {
                Type = "tts_playback",
                Parameters = new()
                {
                    ["command"] = JsonSerializer.SerializeToElement(TtsPlaybackCommands.Clear),
                },
            }
        );

        result.Succeeded.Should().Be(isPageOpen);
        await playback
            .Received(sent)
            .SendAsync(Channel, TtsPlaybackCommands.Clear, Arg.Any<CancellationToken>());
    }
}
