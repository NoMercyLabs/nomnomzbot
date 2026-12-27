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
/// Whether a channel's voice-listener tab is open now. The tab reports in while it has the microphone; a
/// channel that has not been heard from for a while reads as closed. Nothing is stored: after a restart
/// every channel is closed until its tab reports again.
/// </summary>
public interface IVoiceListenerPresence
{
    /// <summary>The channel's listener tab just reported in.</summary>
    void Seen(Guid broadcasterId);

    /// <summary>True when the tab reported in recently enough to count as open.</summary>
    bool IsOpen(Guid broadcasterId);
}
