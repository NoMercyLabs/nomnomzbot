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

namespace NomNomzBot.Application.Abstractions.Transport;

/// <summary>
/// Reads the platform bot's own Twitch user id — the value a bot-signed Helix call sends as
/// <c>moderator_id</c>. Null when no platform bot account is registered (a single-account self-host,
/// where the owner's account is the bot).
/// </summary>
public interface ITwitchBotIdentity
{
    Task<string?> GetBotTwitchUserIdAsync(CancellationToken ct = default);
}
