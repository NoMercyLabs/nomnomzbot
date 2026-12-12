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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Chat.Services;

/// <summary>
/// The one rule for who may send a dashboard chat message as the bot. Only the channel's broadcaster may, and
/// only when the channel has its own active custom Twitch bot; the shared platform bot never counts. Every
/// dashboard send path asks this before it sends as the bot.
/// </summary>
public interface IChatSenderPolicy
{
    /// <summary>
    /// Success when <paramref name="callerId"/> may send as the bot of <paramref name="broadcasterId"/>.
    /// Otherwise a failure with a plain reason; the caller must refuse and never fall back to "you".
    /// </summary>
    Task<Result> CanSendAsBotAsync(
        Guid callerId,
        Guid broadcasterId,
        CancellationToken ct = default
    );
}
