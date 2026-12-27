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

using NomNomzBot.Application.Games.Services;
using NomNomzBot.Infrastructure.Games;
using NomNomzBot.Infrastructure.Games.Catalog;

namespace NomNomzBot.Infrastructure.Tests.Games;

/// <summary>The real live game catalog the bot ships, for tests that build a service by hand.</summary>
internal static class ShippedLiveGames
{
    public static ILiveGameCatalog Catalog() =>
        new LiveGameCatalog([new DropGame(), new RaffleGame()]);
}
