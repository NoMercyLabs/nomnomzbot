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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Games.Frames;

/// <summary>A drop-game player landed their marker.</summary>
public sealed record GameDropFrame
{
    [WireLiteral("drop")]
    public string Kind { get; init; } = "drop";

    /// <summary>1 for the first drop of the round, then counting up; one per player.</summary>
    public required int DropId { get; init; }

    public required string Player { get; init; }

    public required double Landed { get; init; }

    /// <summary>Where the server decided the drop lands, 0 to 100. The overlay path ends exactly here.</summary>
    public required double LandingX { get; init; }

    public required double Distance { get; init; }

    public required bool Hit { get; init; }

    /// <summary>0 to 100: 100 on the target center, 0 at the win radius edge or beyond.</summary>
    public required int Score { get; init; }

    /// <summary>The 64-bit flight seed as a decimal string; the overlay draws the same sway from it everywhere.</summary>
    public required string Seed { get; init; }

    /// <summary>Where the item enters at the top, 0 to 100; the flight still ends on <see cref="LandingX"/>.</summary>
    public required double SpawnX { get; init; }

    /// <summary>
    /// The picture the viewer dropped (<c>!drop me</c>, an emote or an emoji) in place of the pack's payload art;
    /// null drops the pack's own art.
    /// </summary>
    public GameDropImage? Image { get; init; }

    /// <summary>The seeded landing before any bump, 0 to 100; <see cref="LandingX"/> is where the drop finally rests.</summary>
    public double? RawLandingX { get; init; }

    /// <summary>True when an earlier drop bumped this one away from its seeded landing.</summary>
    public bool? Bumped { get; init; }

    /// <summary>How long the fall lasts, in milliseconds; <see cref="Path"/> times are inside this.</summary>
    public int? FlightMs { get; init; }

    /// <summary>The server-resolved path: spawn, the seeded landing when bumped, and the final rest. Times in ms.</summary>
    public List<GameDropWaypoint>? Path { get; init; }
}
