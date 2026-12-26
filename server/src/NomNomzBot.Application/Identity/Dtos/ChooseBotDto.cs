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

/// <summary>Who speaks in chat from now on.</summary>
/// <param name="Choice">
/// "shared" for the shared bot, "streamer" for the streamer's own account, or null to take the bot out of
/// chat. An own bot is chosen by signing it in.
/// </param>
public sealed record ChooseBotDto(string? Choice);
