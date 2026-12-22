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

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Holds the chat notices of mass-ban sweeps to Twitch's bot limit of 20 messages per 30 seconds, so a raid that
/// reaches 200 channels does not send 200 notices at once. The count of notices sent inside the window is read
/// from the stamped batches, so the pace holds across ticks, restarts and instances.
/// </summary>
internal static class MassBanNoticePacer
{
    private const int MaxNotices = 20;

    /// <summary>The span in which at most <see cref="MaxNotices"/> notices may leave.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    /// <summary>How many more notices may go out now, given how many already left inside the window.</summary>
    public static int FreeSlots(int sentInWindow) => Math.Max(0, MaxNotices - sentInWindow);
}
