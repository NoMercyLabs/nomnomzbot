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
using NomNomzBot.Application.Commands.Builtin.Personality;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;

namespace NomNomzBot.Infrastructure.Commands.FeatureAreas;

/// <summary>
/// The points area: <c>!leaderboard</c> is on once the channel has set up at least one leaderboard; the balance
/// commands are on while the channel's currency is switched on.
/// </summary>
public sealed class PointsFeatureProbe(
    IEconomyLeaderboardService leaderboards,
    ICurrencyConfigService currencies
) : IFeatureAreaProbe
{
    public string Area => BuiltinFeatureAreas.Points;

    public Task<FeatureAreaStatus> ProbeAsync(
        Guid broadcasterId,
        string builtinKey,
        CancellationToken ct = default
    ) =>
        (builtinKey == BuiltinResponseSlots.Leaderboard.Key) switch
        {
            true => ProbeLeaderboardAsync(broadcasterId, ct),
            false => ProbeCurrencyAsync(broadcasterId, ct),
        };

    private async Task<FeatureAreaStatus> ProbeCurrencyAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<CurrencyConfigDto> result = await currencies.GetConfigAsync(broadcasterId, ct);
        return result switch
        {
            { IsSuccess: true, Value.IsEnabled: false } => FeatureAreaStatus.Inactive(
                "The currency is switched off."
            ),
            _ => FeatureAreaStatus.Active,
        };
    }

    private async Task<FeatureAreaStatus> ProbeLeaderboardAsync(
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<LeaderboardConfigDto>> result = await leaderboards.ListConfigsAsync(
            broadcasterId,
            ct
        );
        return result switch
        {
            { IsSuccess: true, Value.Count: 0 } => FeatureAreaStatus.Inactive(
                "No leaderboard is set up."
            ),
            _ => FeatureAreaStatus.Active,
        };
    }
}
