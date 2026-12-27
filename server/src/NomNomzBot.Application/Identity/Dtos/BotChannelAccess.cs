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

namespace NomNomzBot.Application.Identity.Dtos;

/// <summary>What stops the bot in one channel. Both states can be true, and each has its own way back.</summary>
/// <param name="IsDisconnected">The streamer's Twitch sign-in is dead: they must sign in again.</param>
/// <param name="Ban">The ban of the shared bot, or null when it is not banned or not the one that speaks.</param>
/// <param name="HasLeft">The streamer sent the bot away; only a new join brings it back.</param>
public sealed record BotChannelAccess(
    bool IsDisconnected,
    BotChannelBan? Ban,
    bool HasLeft = false
)
{
    /// <summary>The bot that speaks here can deliver no line right now.</summary>
    public bool IsBotSilenced => HasLeft || IsDisconnected || Ban is not null;
}
