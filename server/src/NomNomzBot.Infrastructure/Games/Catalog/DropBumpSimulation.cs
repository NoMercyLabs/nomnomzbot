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

using System.Globalization;

namespace NomNomzBot.Infrastructure.Games.Catalog;

/// <summary>One drop going into the simulation: its seeded flight, in arrival order.</summary>
/// <param name="Seed">The per-drop 64-bit seed (decides the push direction of an exact tie).</param>
/// <param name="SpawnTenths">Spawn x in tenths of a track unit (0 to 1000).</param>
/// <param name="LandingTenths">The seeded landing from <see cref="DropFlight"/>, in tenths.</param>
public readonly record struct DropBumpInput(ulong Seed, int SpawnTenths, int LandingTenths);

/// <summary>A point on the drop's path: <c>TimeMs</c> after it entered and <c>XTenths</c> on the track.</summary>
public readonly record struct DropWaypoint(int TimeMs, int XTenths);

/// <summary>The settled drop: where it rests, and the path to draw (2 points, 3 when a bump deflected it).</summary>
public readonly record struct DropBumpResult(
    int FinalTenths,
    bool Bumped,
    IReadOnlyList<DropWaypoint> Path
);

/// <summary>
/// The deterministic bump rules (drop-game.md section 11). A pure function: the same round seed and the same
/// drops in the same order always give the same resting positions, and a TypeScript port that follows the
/// contract below gives identical numbers.
/// Contract: all maths is integer, positions are tenths of a track unit (0 to 1000), time is 60 Hz ticks.
/// Drops arrive in order, one every <see cref="ArrivalGapTicks"/> ticks (the game has no clock; the order is the
/// arrival), and every drop falls for <see cref="FallTicks"/> ticks. A drop whose landing is closer than
/// <see cref="SizeTenths"/> to a drop that already rests is bumped: it is pushed to <c>rest +- SizeTenths</c>
/// (away from it; on an exact tie the direction is bit 0 of <c>seed xor roundSeed</c>, 1 = right), reflected off
/// the side edges (0 and 1000), and checked again, at most <see cref="MaxBumps"/> times. If the last push still
/// overlaps a resting drop, the drop rests at the free spot nearest its seeded landing (scan distance 0, 1, 2 ...
/// tenths; at each distance the lower x first; a spot is free when it is at least <see cref="SizeTenths"/> from
/// every resting drop). A bumped drop first
/// travels to its seeded landing (<see cref="BumpTick"/>) and deflects from there. The score is taken from the
/// FINAL position.
/// </summary>
public static class DropBumpSimulation
{
    public const int TrackTenths = 1000;
    public const int SizeTenths = 60;
    public const int FallTicks = 180;
    public const int BumpTick = 135;
    public const int ArrivalGapTicks = 60;
    public const int MaxBumps = 8;

    private const int TicksPerSecond = 60;
    private const int MsPerSecond = 1000;

    /// <summary>
    /// The round seed: the 32 hex digits of the session id (no dashes, read big endian) split in two 64-bit
    /// halves that are XOR-ed.
    /// </summary>
    public static ulong RoundSeed(Guid roundId)
    {
        string hex = roundId.ToString("N", CultureInfo.InvariantCulture);
        ulong high = ulong.Parse(hex[..16], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        ulong low = ulong.Parse(hex[16..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return high ^ low;
    }

    /// <summary>Whole milliseconds of a tick count, truncated.</summary>
    public static int TicksToMs(int ticks) => ticks * MsPerSecond / TicksPerSecond;

    public static IReadOnlyList<DropBumpResult> Resolve(
        ulong roundSeed,
        IReadOnlyList<DropBumpInput> drops
    )
    {
        List<DropBumpResult> results = new(drops.Count);
        List<int> resting = new(drops.Count);
        foreach (DropBumpInput drop in drops)
        {
            int raw = Math.Clamp(drop.LandingTenths, 0, TrackTenths);
            int x = raw;
            int bumps = 0;
            while (bumps < MaxBumps && TryFindNeighbour(resting, x, out int rest))
            {
                int direction =
                    x > rest ? 1
                    : x < rest ? -1
                    : (((drop.Seed ^ roundSeed) & 1UL) == 1UL ? 1 : -1);
                x = ReflectTenths(rest + (direction * SizeTenths));
                bumps++;
            }

            // A push that keeps hitting other drops ends at the free spot nearest the seeded landing.
            if (TryFindNeighbour(resting, x, out _))
                x = NearestFreeSpot(resting, raw, x);

            List<DropWaypoint> path = [new(0, Math.Clamp(drop.SpawnTenths, 0, TrackTenths))];
            if (x != raw)
                path.Add(new(TicksToMs(BumpTick), raw));
            path.Add(new(TicksToMs(FallTicks), x));
            results.Add(new(x, x != raw, path));
            resting.Add(x);
        }
        return results;
    }

    /// <summary>Scans the track in steps of 1 (tenth), nearest to <paramref name="raw"/> first, lower x on a tie.</summary>
    private static int NearestFreeSpot(List<int> resting, int raw, int fallback)
    {
        for (int distance = 0; distance <= TrackTenths; distance++)
        {
            foreach (int candidate in new[] { raw - distance, raw + distance })
            {
                if (
                    candidate >= 0
                    && candidate <= TrackTenths
                    && !TryFindNeighbour(resting, candidate, out _)
                )
                    return candidate;
            }
        }
        return fallback;
    }

    private static bool TryFindNeighbour(List<int> resting, int x, out int neighbour)
    {
        // The earliest resting drop within one drop size wins; arrival order keeps this stable.
        foreach (int rest in resting)
        {
            if (Math.Abs(x - rest) < SizeTenths)
            {
                neighbour = rest;
                return true;
            }
        }
        neighbour = 0;
        return false;
    }

    /// <summary>Folds a position back onto 0..1000 like a ball off a side wall (integer, no clamping pile-up).</summary>
    private static int ReflectTenths(int x)
    {
        int period = 2 * TrackTenths;
        int m = ((x % period) + period) % period;
        return m > TrackTenths ? period - m : m;
    }
}
