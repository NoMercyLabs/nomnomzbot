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

namespace NomNomzBot.Application.Commands.Services;

/// <summary>
/// Decides whether a counter moved upward across a threshold. A crossing counts once: only when the
/// previous value was below the threshold and the current value reached it.
/// </summary>
public static class ThresholdCrossingDetector
{
    public static bool Crossed(long previous, long current, long threshold) =>
        previous < threshold && threshold <= current;

    public static IReadOnlyList<long> CrossedAll(
        long previous,
        long current,
        IReadOnlyList<long> thresholds
    )
    {
        List<long> crossed = [];
        foreach (long threshold in thresholds)
        {
            if (Crossed(previous, current, threshold))
                crossed.Add(threshold);
        }

        return crossed;
    }
}
