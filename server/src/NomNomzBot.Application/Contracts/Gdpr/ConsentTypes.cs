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

namespace NomNomzBot.Application.Contracts.Gdpr;

/// <summary>The closed consent-type vocabulary of the consent ledger (gdpr-crypto.md O.5 [VC:enum]).</summary>
public static class ConsentTypes
{
    public const string TosPrivacy = "tos_privacy";
    public const string Age18Gambling = "age_18_gambling";
    public const string PronounSpecialCategory = "pronoun_special_category";
    public const string LeaderboardOptIn = "leaderboard_opt_in";
    public const string Marketing = "marketing";

    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal)
    {
        TosPrivacy,
        Age18Gambling,
        PronounSpecialCategory,
        LeaderboardOptIn,
        Marketing,
    };
}
