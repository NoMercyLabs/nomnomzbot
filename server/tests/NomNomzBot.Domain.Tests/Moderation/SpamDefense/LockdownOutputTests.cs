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
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Domain.Tests.Moderation.SpamDefense;

/// <summary>
/// Lockdown also silences the channel's own output a raid would hijack: alerts, TTS and overlay chat.
/// The output comes back the moment the window ends, by hand or on its timer.
/// </summary>
public class LockdownOutputTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 22, 20, 0, 0, TimeSpan.Zero);

    private static readonly LockdownOutput[] AllOutputs =
    [
        LockdownOutput.Alerts,
        LockdownOutput.Tts,
        LockdownOutput.OverlayChat,
    ];

    private static LockdownWindow NewWindow() =>
        new("twitch", "hate raid", T0, TimeSpan.FromMinutes(10));

    [Fact]
    public void An_active_window_silences_alerts_tts_and_overlay_chat()
    {
        LockdownWindow window = NewWindow();

        AllOutputs
            .Where(o => window.Silences(o, T0.AddMinutes(1)))
            .Should()
            .BeEquivalentTo(AllOutputs);
    }

    [Fact]
    public void Ending_the_window_early_brings_every_output_back()
    {
        LockdownWindow window = NewWindow();
        window.EndEarly(T0.AddMinutes(2));

        AllOutputs.Where(o => window.Silences(o, T0.AddMinutes(2))).Should().BeEmpty();
    }

    [Fact]
    public void An_expired_window_brings_every_output_back()
    {
        LockdownWindow window = NewWindow();

        AllOutputs.Where(o => window.Silences(o, T0.AddMinutes(10))).Should().BeEmpty();
    }
}
