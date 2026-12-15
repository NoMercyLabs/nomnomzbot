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

namespace NomNomzBot.Application.Music.Services;

/// <summary>
/// The one estimate of how long a viewer waits for a queued track. <c>!queue</c> and the <c>!sr</c>
/// confirmation both read it here, so the wait a viewer is told never differs between the two.
/// </summary>
public static class QueueWait
{
    /// <summary>
    /// What still has to play before the entry at the zero-based <paramref name="position"/> starts: the rest
    /// of the current track plus every queued track ahead of it.
    /// </summary>
    public static TimeSpan Before(MusicQueue queue, int position)
    {
        NowPlaying? current = queue.CurrentTrack;
        int remainingMs = (current is { IsPlaying: true }) switch
        {
            true => Math.Max(0, current.DurationMs - current.ProgressMs),
            false => 0,
        };
        long aheadMs = queue.Queue.Take(position).Sum(item => (long)item.DurationMs);
        return TimeSpan.FromMilliseconds(remainingMs + aheadMs);
    }

    /// <summary>The wait as <c>m:ss</c> (minutes are not capped at 59, so 75 minutes reads <c>75:00</c>).</summary>
    public static string Format(TimeSpan wait) =>
        $"{(int)wait.TotalMinutes}:{wait.Seconds:00}";
}
