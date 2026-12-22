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
/// Tells whether a chat line uses an emote of the channel's own Twitch set that a separate bot account cannot
/// use: a subscriber tier, follower or Bits tier emote. Such a line shows as plain text when the bot posts it.
/// Reads only cached emote data, never Twitch; an empty cache answers false.
/// </summary>
public interface IChannelGatedEmoteDetector
{
    Task<bool> HoldsChannelGatedEmoteAsync(
        Guid broadcasterId,
        string text,
        CancellationToken cancellationToken = default
    );
}
