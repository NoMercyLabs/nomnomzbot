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
/// Gives the points back for paid TTS lines that nobody heard when the overlay queue was cleared. Call
/// <see cref="Begin"/>, send the clear with its id to the page, then call <see cref="FinishAsync"/>.
/// </summary>
public interface ITtsClearedQueueRefund
{
    /// <summary>Notes which paid lines are in the overlay queue now, and gives the clear its id.</summary>
    TtsQueueClear Begin(Guid broadcasterId);

    /// <summary>
    /// Waits shortly for the page's answer when <paramref name="pageIsOpen"/>, then cancels the redemption of every
    /// line the page did not report as started. A page that never answers counts as "nobody heard it". Each
    /// redemption is refunded once. Returns how many were refunded.
    /// </summary>
    Task<int> FinishAsync(TtsQueueClear clear, bool pageIsOpen);
}
