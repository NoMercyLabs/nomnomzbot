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

using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;

namespace NomNomzBot.Infrastructure.Commands.FeatureAreas;

/// <summary>The game the command plays (its key is the game type) is switched on in the channel game config.</summary>
public sealed class GamesFeatureProbe(IGameService games) : IFeatureAreaProbe
{
    public string Area => BuiltinFeatureAreas.Games;

    public async Task<FeatureAreaStatus> ProbeAsync(
        Guid broadcasterId,
        string builtinKey,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<GameConfigDto>> result = await games.ListGamesAsync(broadcasterId, ct);
        if (result.IsFailure)
            return FeatureAreaStatus.Active;

        bool on = result.Value.Any(g =>
            g.IsEnabled && string.Equals(g.GameType, builtinKey, StringComparison.OrdinalIgnoreCase)
        );
        return on switch
        {
            true => FeatureAreaStatus.Active,
            false => FeatureAreaStatus.Inactive($"The {builtinKey} game is turned off."),
        };
    }
}
