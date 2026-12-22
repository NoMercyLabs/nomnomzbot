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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// While a lockdown window is open the channel's alerts, TTS and overlay chat are silenced, on every
/// platform's output, and they come back as soon as the window ends — by hand or on its timer.
/// </summary>
public partial class LockdownServiceTests
{
    private static readonly LockdownOutput[] AllOutputs =
    [
        LockdownOutput.Alerts,
        LockdownOutput.Tts,
        LockdownOutput.OverlayChat,
    ];

    private async Task<List<LockdownOutput>> SilencedOutputsAsync(Guid broadcasterId)
    {
        List<LockdownOutput> silenced = [];
        foreach (LockdownOutput output in AllOutputs)
            if (await RunAsync(s => s.IsOutputSilencedAsync(broadcasterId, output)))
                silenced.Add(output);
        return silenced;
    }

    [Fact]
    public async Task Output_is_silenced_while_locked_down_and_returns_when_ended_by_hand()
    {
        (await SilencedOutputsAsync(Channel)).Should().BeEmpty();

        Result<LockdownWindowStatus> engaged = await EngageAsync(
            "twitch",
            LockdownControl.SlowMode
        );
        engaged.IsSuccess.Should().BeTrue();
        (await SilencedOutputsAsync(Channel)).Should().BeEquivalentTo(AllOutputs);
        (await SilencedOutputsAsync(Guid.NewGuid())).Should().BeEmpty();

        _time.Advance(TimeSpan.FromMinutes(1));
        Result<LockdownWindowStatus> ended = await RunAsync(s => s.EndAsync(Channel, "twitch"));
        ended.IsSuccess.Should().BeTrue();

        (await SilencedOutputsAsync(Channel)).Should().BeEmpty();
    }

    [Fact]
    public async Task Output_returns_when_the_window_runs_out_even_before_the_room_is_restored()
    {
        await EngageAsync("twitch", LockdownControl.SlowMode);
        (await SilencedOutputsAsync(Channel)).Should().BeEquivalentTo(AllOutputs);

        _time.Advance(TimeSpan.FromMinutes(_policy.LockdownMinutes));

        Windows().Single().RestoredAt.Should().BeNull();
        (await SilencedOutputsAsync(Channel)).Should().BeEmpty();
    }
}
