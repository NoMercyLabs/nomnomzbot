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

using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// The variables that say what a viewer is allowed to do. Actions trust them (song request limits, TTS gates), so
/// only the bot may set them. Script code and widget code write their own variables, so theirs are dropped; the
/// action then treats the caller as a plain viewer with no bits.
/// </summary>
public static class ViewerStandingClaims
{
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "user.role",
        "user.bits",
    };

    public static Dictionary<string, string> Without(
        IReadOnlyDictionary<string, string> variables
    ) => variables.Where(v => !Names.Contains(v.Key)).ToDictionary(v => v.Key, v => v.Value);

    /// <summary>The bits the triggering viewer gave; 0 when the run carries none.</summary>
    public static int BitsOf(IReadOnlyDictionary<string, string> variables) =>
        int.TryParse(variables.GetValueOrDefault("user.bits"), out int bits) ? bits : 0;

    /// <summary>
    /// Whether an amount is money: a Super Chat or a Kick gift travels in the same number as Twitch bits. A run
    /// without a platform is a Twitch run.
    /// </summary>
    public static bool PaidInMoney(int amount, string? platform) =>
        amount > 0 && platform is not null && platform != AuthEnums.Platform.Twitch;
}
