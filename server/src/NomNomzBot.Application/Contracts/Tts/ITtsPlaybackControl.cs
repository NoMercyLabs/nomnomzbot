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

namespace NomNomzBot.Application.Contracts.Tts;

/// <summary>
/// Controls the speech that plays on the channel's TTS page. The dashboard buttons and the pipeline step both
/// use it, so a cleared queue gives the points of its paid lines back whoever cleared it.
/// </summary>
public interface ITtsPlaybackControl
{
    /// <summary>
    /// Sends one of <see cref="TtsPlaybackCommands"/> to the channel's TTS page. The page owns the live queue,
    /// so nothing comes back; with no page open the command reaches nobody.
    /// </summary>
    Task SendAsync(Guid broadcasterId, string command, CancellationToken ct = default);
}
