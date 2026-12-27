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
/// What the overlay page tells the server about the speech it plays. Only the page knows which lines were
/// really heard, so a cleared queue refunds by these reports.
/// </summary>
public interface ITtsPlaybackReports
{
    /// <summary>
    /// The page started to play this line, so the viewers hear it. False when the line was refunded already by a
    /// clear this page never received: the page must stop it.
    /// </summary>
    bool LineStarted(Guid broadcasterId, int lineId);

    /// <summary>
    /// The page emptied its queue for the clear <paramref name="clearId"/> and dropped these lines unheard. An
    /// answer to an unknown or finished clear changes nothing.
    /// </summary>
    void QueueCleared(Guid broadcasterId, Guid clearId, IReadOnlyList<int> droppedLineIds);
}
