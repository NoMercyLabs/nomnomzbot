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

namespace NomNomzBot.Infrastructure.Games.Catalog;

/// <summary>Where one drop enters and where it lands, both on the 0 to 100 track.</summary>
public readonly record struct DropFlightPath(double SpawnX, double LandingX);

/// <summary>
/// The server-seeded drop result (drop-game.md section 2). One 64-bit seed decides the whole flight:
/// the same seed, target, spread and boost always give the same path. The overlay only animates it.
/// Draw order is part of the contract: draw 1 is the spawn, draw 2 is the landing offset, and draw 3 redraws a spawn
/// that is closer than <see cref="MinTravel"/> to the landing, so the final spawn is always at least that far away.
/// A landing past an edge is reflected off it, never clamped.
/// </summary>
public static class DropFlight
{
    /// <summary>The least sideways travel of a drop, in track units, so no drop falls straight down.</summary>
    public const double MinTravel = 20.0;

    private const double TrackLength = 100.0;
    private const ulong SpawnSteps = 1001UL;
    private const ulong OffsetSteps = 20001UL;
    private const double OffsetUnit = 10000.0;

    /// <param name="seed">The per-drop 64-bit seed.</param>
    /// <param name="target">The target position on the track.</param>
    /// <param name="spread">Half width of the landing range, in track units.</param>
    /// <param name="boost">0 to 1: pulls the landing toward the target (the luck plug-in point).</param>
    public static DropFlightPath Compute(ulong seed, double target, double spread, double boost)
    {
        Xoshiro256StarStar stream = new(seed);
        double spawnX = (stream.Next() % SpawnSteps) / 10.0;
        double offset = ((long)(stream.Next() % OffsetSteps) - 10000L) / OffsetUnit;
        double landing = target + offset * (1.0 - boost) * spread;
        double landed = Math.Round(Reflect(landing), 1, MidpointRounding.AwayFromZero);

        // Draw 3 redraws a too-close spawn uniformly from [0, landed - Min] and [landed + Min, 100], so the drop
        // always travels at least MinTravel sideways and no single distance piles up.
        ulong redraw = stream.Next();
        if (Math.Abs(landed - spawnX) < MinTravel)
        {
            double left = Math.Max(0.0, landed - MinTravel);
            double right = Math.Max(0.0, TrackLength - landed - MinTravel);
            double p = (redraw % SpawnSteps) / (double)SpawnSteps * (left + right);
            spawnX = p < left ? p : landed + MinTravel + (p - left);
        }

        return new(Math.Round(spawnX, 1, MidpointRounding.AwayFromZero), landed);
    }

    /// <summary>Folds a position back onto the track like a ball off a wall, so nothing piles up at 0 or 100.</summary>
    private static double Reflect(double x)
    {
        double period = 2.0 * TrackLength;
        double m = ((x % period) + period) % period;
        return m > TrackLength ? period - m : m;
    }
}
