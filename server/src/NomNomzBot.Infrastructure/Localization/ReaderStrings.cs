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

namespace NomNomzBot.Infrastructure.Localization;

/// <summary>The shared dashboard texts in the reader's language; English where that language has no word.</summary>
internal static class ReaderStrings
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Dutch = new(() =>
        EnglishStrings.Load("NomNomzBot.Infrastructure.I18n.Nl.")
    );

    public static string? Find(string? language, string key) =>
        language switch
        {
            "nl" => Dutch.Value.GetValueOrDefault(key.Replace('.', '_'))
                ?? EnglishStrings.Find(key),
            _ => EnglishStrings.Find(key),
        };
}
