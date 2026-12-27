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

namespace NomNomzBot.Application.Obs;

/// <summary>
/// The sound delays OBS accepts in <c>SetInputAudioSyncOffset</c>, in milliseconds. A positive delay plays the
/// sound later, a negative one plays it earlier.
/// </summary>
public static class ObsSyncOffsetLimits
{
    public const int MinMs = -950;
    public const int MaxMs = 20_000;

    /// <summary>Whole milliseconds inside the range OBS accepts.</summary>
    public static int Clamp(double milliseconds) =>
        (int)Math.Round(Math.Clamp(milliseconds, MinMs, MaxMs));
}
