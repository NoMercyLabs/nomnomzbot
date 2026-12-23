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

namespace NomNomzBot.Infrastructure.Commands.Builtins;

/// <summary>
/// <c>!leaderboard</c> (legacy parity, S068d) — replies with the top entries of the channel's leaderboard,
/// read live from <see cref="IEconomyLeaderboardService"/> (economy.md §3.8/§4) — the same service and
/// ranking the dashboard's Leaderboards screen renders. No leaderboard configuration UI exists to mark one
/// config as "the" default, so this picks the first public config (channel's own authored ordering from
/// <see cref="IEconomyLeaderboardService.ListConfigsAsync"/>), falling back to the first config of any
/// visibility when none is public — never inventing ranking data of its own.
/// </summary>
public sealed class LeaderboardBuiltin(
    IEconomyLeaderboardService leaderboards,
    ICurrencyConfigService currencies,
    IBuiltinResponseComposer composer
) : IBuiltinCommand
{
    public string BuiltinKey => BuiltinResponseSlots.Leaderboard.Key;
    public string? FeatureArea => BuiltinFeatureAreas.Points;
    public int DefaultCooldownSeconds => 90;
    public int DefaultMinPermissionLevel => 0;
    public IReadOnlyList<CommandArgument> Arguments => [];

    private const int TopN = 5;

    /// <summary>The ranked metrics whose values are amounts of the channel's currency.</summary>
    private static readonly HashSet<string> CurrencyMetrics = new(StringComparer.OrdinalIgnoreCase)
    {
        "balance",
        "earned",
        "spent",
    };

    public async Task<Result<string>> ExecuteAsync(
        BuiltinCommandContext context,
        CancellationToken ct = default
    )
    {
        Result<IReadOnlyList<LeaderboardConfigDto>> configs = await leaderboards.ListConfigsAsync(
            context.BroadcasterId,
            ct
        );

        LeaderboardConfigDto? config = (configs is { IsSuccess: true, Value.Count: > 0 }) switch
        {
            true => configs.Value.FirstOrDefault(c => c.IsPublic) ?? configs.Value[0],
            false => null,
        };

        if (config is null)
        {
            string none = await composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinKey,
                    Slot = BuiltinResponseSlots.Leaderboard.None,
                    NeutralFallback = "No leaderboard is configured for this channel yet.",
                },
                ct
            );
            return Result.Success(none);
        }

        Result<IReadOnlyList<LeaderboardEntryDto>> ranking = await leaderboards.GetRankingAsync(
            context.BroadcasterId,
            config.Id,
            TopN,
            ct
        );

        if (ranking.IsFailure || ranking.Value.Count == 0)
        {
            string empty = await composer.ComposeAsync(
                new()
                {
                    BroadcasterId = context.BroadcasterId,
                    Personality = context.Personality,
                    BuiltinKey = BuiltinKey,
                    Slot = BuiltinResponseSlots.Leaderboard.Empty,
                    NeutralFallback = "The leaderboard doesn't have any ranked entries yet.",
                },
                ct
            );
            return Result.Success(empty);
        }

        CurrencyConfigDto? currency = await LoadCurrencyAsync(context, config.Metric, ct);

        string list = string.Join(" | ", ranking.Value.Select(e => FormatRow(e, currency)));

        string message = await composer.ComposeAsync(
            new()
            {
                BroadcasterId = context.BroadcasterId,
                Personality = context.Personality,
                BuiltinKey = BuiltinKey,
                Slot = BuiltinResponseSlots.Leaderboard.Top,
                NeutralFallback = currency switch
                {
                    null => "Top {leaderboard.metric}: {leaderboard.list}",
                    _ => "Top {leaderboard.metric} in {leaderboard.currency}: {leaderboard.list}",
                },
                Variables = new Dictionary<string, string>
                {
                    ["leaderboard.metric"] = config.Metric,
                    ["leaderboard.list"] = list,
                    ["leaderboard.count"] = ranking.Value.Count.ToString(),
                    ["leaderboard.currency"] = currency switch
                    {
                        null => string.Empty,
                        _ => currency.CurrencyNamePlural ?? currency.CurrencyName,
                    },
                },
            },
            ct
        );
        return Result.Success(message);
    }

    /// <summary>The channel's currency when the ranked metric counts it; <c>null</c> for any other metric.</summary>
    private async Task<CurrencyConfigDto?> LoadCurrencyAsync(
        BuiltinCommandContext context,
        string metric,
        CancellationToken ct
    )
    {
        if (!CurrencyMetrics.Contains(metric))
            return null;

        Result<CurrencyConfigDto> currency = await currencies.GetConfigAsync(
            context.BroadcasterId,
            ct
        );
        return currency.IsSuccess ? currency.Value : null;
    }

    /// <summary>One row, <c>#1 Name (120 Acorns)</c>: the singular name for exactly 1, the plural otherwise.</summary>
    private static string FormatRow(LeaderboardEntryDto entry, CurrencyConfigDto? currency)
    {
        string value = currency switch
        {
            null => entry.Value.ToString(),
            _ => $"{entry.Value} {CurrencyUnit(currency, entry.Value)}",
        };
        return $"#{entry.Rank} {entry.DisplayName} ({value})";
    }

    private static string CurrencyUnit(CurrencyConfigDto currency, long value) =>
        value == 1 ? currency.CurrencyName : currency.CurrencyNamePlural ?? currency.CurrencyName;
}
