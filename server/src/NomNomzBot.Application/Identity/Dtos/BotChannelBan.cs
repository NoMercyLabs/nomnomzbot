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

/// <summary>A bot account the streamer banned from their channel.</summary>
/// <param name="BotTwitchUserId">The banned account's Twitch user id; empty when Twitch did not name it.</param>
/// <param name="BotUsername">The banned account's login.</param>
/// <param name="Since">When Twitch reported the ban.</param>
public sealed record BotChannelBan(string BotTwitchUserId, string BotUsername, DateTime Since);
