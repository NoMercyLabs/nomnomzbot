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

using System.Globalization;

namespace NomNomzBot.Application.Games;

/// <summary>The settings a live game reads, and the one way a stored setting is read as a number.</summary>
public static class LiveGameSettings
{
    private const decimal MaximumSeconds = 3600m;

    /// <summary>
    /// The timing the engine reads for this game, then the game's own settings. Only a game that starts by
    /// itself waits between two rounds.
    /// </summary>
    public static IReadOnlyList<LiveGameSetting> For(LiveGameManifest manifest)
    {
        List<LiveGameSetting> settings =
        [
            new(
                LiveGameTiming.RoundSecondsKey,
                Minimum: 1m,
                MaximumSeconds,
                (decimal)manifest.LobbyWindow.TotalSeconds,
                IsSeconds: true
            ),
        ];
        if (manifest.AutoStartOnInput)
            settings.Add(
                new(
                    LiveGameTiming.RestartCooldownSecondsKey,
                    Minimum: 0m,
                    MaximumSeconds,
                    (decimal)LiveGameTiming.DefaultRestartCooldown.TotalSeconds,
                    IsSeconds: true
                )
            );
        settings.AddRange(manifest.Settings ?? []);
        return settings;
    }

    /// <summary>The stored number under <paramref name="key"/>; null when it is absent or not a number.</summary>
    public static decimal? NumberOf(IReadOnlyDictionary<string, object?>? config, string key)
    {
        string? text = Convert.ToString(
            config?.GetValueOrDefault(key),
            CultureInfo.InvariantCulture
        );
        if (
            decimal.TryParse(
                text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out decimal number
            )
        )
            return number;
        return null;
    }
}
