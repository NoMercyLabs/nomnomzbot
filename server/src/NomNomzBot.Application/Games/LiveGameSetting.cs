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

namespace NomNomzBot.Application.Games;

/// <summary>
/// One number a live game reads from <c>GameConfig.ConfigJson</c>, with the limits a save is held to.
/// <paramref name="IsSeconds"/> marks a time, which is always a whole number of seconds.
/// </summary>
public sealed record LiveGameSetting(
    string Key,
    decimal Minimum,
    decimal Maximum,
    decimal Default,
    bool IsSeconds = false
)
{
    public bool Accepts(decimal value) =>
        value >= Minimum && value <= Maximum && (!IsSeconds || decimal.Truncate(value) == value);
}
