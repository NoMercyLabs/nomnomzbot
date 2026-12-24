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

/// <summary>A bot account the way viewers see it in chat.</summary>
/// <param name="TwitchUserId">The Twitch id of the account.</param>
/// <param name="Login">The Twitch login of the account.</param>
/// <param name="PictureUrl">The profile picture, or null when it is not known.</param>
public sealed record BotAccountNameDto(string TwitchUserId, string Login, string? PictureUrl);
