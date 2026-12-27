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

namespace NomNomzBot.Domain.Platform.Interfaces;

/// <summary>
/// The streamer's main channel, as every platform presence names it. <paramref name="TwitchChannelId"/> is null
/// when the main channel is not on Twitch, so the id of another platform never reaches Twitch.
/// </summary>
public sealed record MainChannelIdentity(string Login, string? TwitchChannelId);
