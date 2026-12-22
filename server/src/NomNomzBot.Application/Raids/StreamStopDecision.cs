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

namespace NomNomzBot.Application.Raids;

/// <summary>What a pipeline step that ends the broadcast does, given the channel's outgoing raid.</summary>
public enum StreamStopDecision
{
    /// <summary>No raid is waiting: stop the stream now, as always.</summary>
    StopNow,

    /// <summary>A raid is started and not committed: the stop waits for Twitch's commit signal.</summary>
    Held,

    /// <summary>The raid committed and the stream is already stopped: a second stop does nothing.</summary>
    AlreadyStopped,
}
