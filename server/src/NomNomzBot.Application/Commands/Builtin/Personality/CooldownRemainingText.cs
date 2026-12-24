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

namespace NomNomzBot.Application.Commands.Builtin.Personality;

/// <summary>
/// Words the time left on a command cooldown for the <c>system/cooldown</c> reply: whole seconds rounded UP
/// ("12s"), and "m:ss" from one minute on ("2:05"). Rounding up means the line never promises a command is
/// ready before it is.
/// </summary>
public static class CooldownRemainingText
{
    /// <summary>The <c>{prefix}</c>, <c>{command}</c> and <c>{remaining}</c> variables of the cooldown reply.</summary>
    public static IReadOnlyDictionary<string, string> Variables(
        string prefix,
        string commandName,
        TimeSpan remaining
    ) =>
        new Dictionary<string, string>
        {
            ["prefix"] = prefix,
            ["command"] = commandName,
            ["remaining"] = Format(remaining),
        };

    public static string Format(TimeSpan remaining)
    {
        int seconds = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
        return seconds switch
        {
            < 60 => string.Create(CultureInfo.InvariantCulture, $"{seconds}s"),
            _ => string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}"),
        };
    }
}
