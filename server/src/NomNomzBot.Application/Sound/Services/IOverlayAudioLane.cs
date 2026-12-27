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

namespace NomNomzBot.Application.Sound.Services;

/// <summary>
/// The server's view of a channel's overlay audio lane: TTS lines and unhandled clips play there one after
/// another, so a line sent now starts only when the lane is free. The music duck and the "wait until it
/// finished" steps use this to time the end of the audio, not just its own length.
/// </summary>
public interface IOverlayAudioLane
{
    /// <summary>Adds one item to the lane. Returns the milliseconds from now until that item has finished.</summary>
    int Enqueue(Guid broadcasterId, int durationMs);

    /// <summary>The milliseconds from now until everything in the lane has finished; 0 when it is free.</summary>
    int RemainingMs(Guid broadcasterId);

    /// <summary>
    /// Adds a clip. The overlay stops the clip that is playing and starts the new one at once, so the time
    /// of the stopped clip leaves the lane. With no clip playing, the new one waits like any item.
    /// </summary>
    void EnqueueClip(Guid broadcasterId, int durationMs);

    /// <summary>The milliseconds from now until the newest clip has finished; 0 when it has.</summary>
    int ClipRemainingMs(Guid broadcasterId);

    /// <summary>Frees the lane at once: the overlay dropped everything in it.</summary>
    void Clear(Guid broadcasterId);
}
