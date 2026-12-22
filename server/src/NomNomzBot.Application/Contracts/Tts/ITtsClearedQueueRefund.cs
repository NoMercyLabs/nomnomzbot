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
/// Gives the points back for paid TTS lines that were dropped when the dashboard cleared the overlay queue.
/// The audio page owns the live queue, so the server keeps its own list of paid lines that wait to play.
/// </summary>
public interface ITtsClearedQueueRefund
{
    /// <summary>
    /// Cancels the redemption of every paid line of the channel that had not started playing; a line that
    /// already started, or was refunded before, is left alone. Returns how many redemptions were refunded.
    /// </summary>
    Task<int> RefundClearedAsync(Guid broadcasterId, CancellationToken ct = default);
}
