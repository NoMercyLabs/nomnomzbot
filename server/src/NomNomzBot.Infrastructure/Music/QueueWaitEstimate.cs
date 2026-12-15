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

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// Works out where a new request lands in the queue and how long the requester waits for it.
/// </summary>
public static class QueueWaitEstimate
{
    /// <summary>
    /// The position is the number of songs ahead plus one. The song now playing is not a position, but what is left of it counts in the wait.
    /// A song with an unknown length counts as <paramref name="averageLength" />.
    /// </summary>
    public static (int Position, TimeSpan Wait) Estimate(
        IReadOnlyList<TimeSpan?> lengthsAhead,
        TimeSpan remainingOnCurrent,
        TimeSpan averageLength
    )
    {
        TimeSpan wait = remainingOnCurrent > TimeSpan.Zero ? remainingOnCurrent : TimeSpan.Zero;
        foreach (TimeSpan? length in lengthsAhead)
            wait += length ?? averageLength;

        return (lengthsAhead.Count + 1, wait);
    }

    /// <summary>
    /// Gives "under a minute", "about 4 min", or "about 1 h 5 min". Minutes round to the nearest whole minute.
    /// </summary>
    public static string FormatWait(TimeSpan wait)
    {
        if (wait < TimeSpan.FromMinutes(1))
            return "under a minute";

        int totalMinutes = (int)Math.Round(wait.TotalMinutes, MidpointRounding.AwayFromZero);
        int hours = totalMinutes / 60;
        int minutes = totalMinutes % 60;

        if (hours == 0)
            return $"about {minutes} min";

        return minutes == 0 ? $"about {hours} h" : $"about {hours} h {minutes} min";
    }
}
