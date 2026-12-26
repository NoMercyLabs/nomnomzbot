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

namespace NomNomzBot.Application.Chat.Services;

/// <summary>
/// Remembers, for a short window, which chat content was just removed (deleted, purged, banned, cleared), per
/// broadcaster. A removal can be known before the removed line reaches the overlay; the overlay push asks here and
/// skips a line that is already gone. The bot records its own delete or ban here BEFORE it calls the platform.
/// </summary>
public interface IRetractedChatRegistry
{
    /// <summary>One message was removed.</summary>
    void RetractMessage(Guid broadcasterId, string messageId);

    /// <summary>
    /// Every line the chatter wrote up to now was removed (purge, timeout, ban). The chatter is the pair
    /// <paramref name="platform"/> and <paramref name="userId"/>: the same id on another platform is someone else.
    /// </summary>
    void RetractUser(Guid broadcasterId, string platform, string userId);

    /// <summary>Every line in the channel up to now was removed (chat clear).</summary>
    void RetractAll(Guid broadcasterId);

    /// <summary>
    /// True when the message id, or its chatter's lines up to <paramref name="messageAt"/>, or the whole channel's
    /// lines up to <paramref name="messageAt"/>, were removed inside the window. A line written after the removal
    /// (a chatter back from a short timeout) is not hidden.
    /// </summary>
    bool IsRetracted(
        Guid broadcasterId,
        string messageId,
        string platform,
        string userId,
        DateTimeOffset messageAt
    );
}
