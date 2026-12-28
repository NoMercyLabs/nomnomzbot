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

namespace NomNomzBot.Application.Moderation.Dtos;

/// <summary>
/// One raid wave a person still has to look at. `WatchOnly` is true when the bot only watched: it held nobody
/// back, and `Accounts` are the ones it saw. Otherwise `Accounts` are the ones it holds back now.
/// </summary>
public sealed record RaidWaveReviewDto(
    Guid Id,
    string Provider,
    DateTime OpenedAt,
    bool WatchOnly,
    List<RaidWaveAccountDto> Accounts
);

/// <summary>One account of a raid wave, with the chat line that made the bot mark it.</summary>
public sealed record RaidWaveAccountDto(
    string PlatformUserId,
    string Login,
    string Sample,
    DateTime MarkedAt
);
