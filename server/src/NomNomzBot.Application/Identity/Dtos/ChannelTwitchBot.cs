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

/// <summary>
/// The dedicated Twitch bot account that speaks in a channel: its Twitch user id and login.
/// <paramref name="IsOwn"/> marks the channel's own bot, which signs with its own token.
/// </summary>
public sealed record ChannelTwitchBot(string TwitchUserId, string Username, bool IsOwn = false);
