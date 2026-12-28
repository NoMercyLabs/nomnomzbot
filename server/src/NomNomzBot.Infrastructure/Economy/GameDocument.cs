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

using System.Text.Json;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// Reads and writes the free-form JSON of a game (its settings, the state and the outcome of a round) with
/// System.Text.Json, which the API uses too: Newtonsoft stores a value the API received as its type, not as
/// the value, and hands the API arrays that come out empty.
/// </summary>
internal static class GameDocument
{
    public static Dictionary<string, object?>? Read(string? json) =>
        (json is null) switch
        {
            true => null,
            false => JsonSerializer.Deserialize<Dictionary<string, object?>>(json),
        };

    public static string? Write(IReadOnlyDictionary<string, object?>? document) =>
        (document is null) switch
        {
            true => null,
            false => JsonSerializer.Serialize(document),
        };
}
