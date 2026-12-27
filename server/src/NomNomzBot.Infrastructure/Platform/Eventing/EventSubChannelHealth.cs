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

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>The health of one channel's Twitch connection.</summary>
/// <param name="Reason">Why most of its broken topics are broken, or null when no topic is broken.</param>
public sealed record EventSubChannelHealth(
    Guid BroadcasterId,
    string ChannelDisplayName,
    bool IsDisconnected,
    string? BannedBotUsername,
    int BrokenTopicCount,
    string? Reason
)
{
    public bool IsBroken => IsDisconnected || BannedBotUsername is not null || BrokenTopicCount > 0;
}
