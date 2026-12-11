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

namespace NomNomzBot.Infrastructure.Content.Widgets;

/// <summary>
/// The drawn height of the two music cards (Now Playing and SR Queue), which a streamer stacks. Their browser
/// source is exactly the card plus its top and bottom margins, so the margins are the real free space and two
/// stacked sources leave the gap the margins say. The heights are measured in a browser at scale 100.
/// </summary>
internal static class MusicCardHeight
{
    /// <summary>One queue row (36 px) and the 5 px gap above it, at the 1.45 card weight of the theme.</summary>
    private const double QueueRow = 59.45;

    /// <summary>A theme card draws one design pixel as 1.45 px (<c>--nnz-u</c> on <c>.nnz-card</c>).</summary>
    private const double CardWeight = 1.45;

    /// <summary>What the card layout is taller than the pill, without the progress bar.</summary>
    private const double CardLayoutExtra = 5.8;

    private sealed record Look(
        double OneRowQueue,
        double Pill,
        double PillBar,
        double CardBar,
        double ShadowReach
    );

    // ShadowReach is --nnz-shadow-reach of overlay-theme.css in design pixels, before the card weight.
    // Pill was measured again on 2026-12-11 with the 18 px requester row, rounded up so a source never clips.
    private static readonly Look Sticker = new(141.9, 114.1, 21, 28.3, 10);

    private static readonly Dictionary<string, Look> Looks = new(StringComparer.Ordinal)
    {
        ["sticker"] = Sticker,
        ["ink"] = new(131.9, 104.1, 13, 20.3, 10),
        ["print"] = new(139.9, 112.1, 21, 28.3, 6),
        ["classic"] = new(133.9, 106.1, 13, 20.3, 0),
    };

    public static double Queue(string? theme, int rows) =>
        Of(theme).OneRowQueue + (rows - 1) * QueueRow;

    public static double NowPlaying(string? theme, bool cardLayout, bool progressBar)
    {
        Look look = Of(theme);
        double height = look.Pill + (cardLayout ? CardLayoutExtra : 0);
        double bar = cardLayout ? look.CardBar : look.PillBar;

        return progressBar ? height + bar : height;
    }

    /// <summary>The screen pixels the theme's shadow needs around the card; a smaller margin is raised to it.</summary>
    public static double ShadowReach(string? theme, double scale) =>
        Of(theme).ShadowReach * CardWeight * scale;

    private static Look Of(string? theme) =>
        theme is not null && Looks.TryGetValue(theme, out Look? look) ? look : Sticker;
}
