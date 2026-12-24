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

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>Tells whether a value in a request is what is already stored.</summary>
internal static class SavedValue
{
    /// <summary>
    /// True when both say the same. An empty text, zero, false or an empty list says the same as nothing:
    /// a form sends one of these for a field that was never filled in.
    /// </summary>
    public static bool IsSame(JsonElement wanted, JsonElement stored) =>
        JsonElement.DeepEquals(wanted, stored) || (IsNothing(wanted) && IsNothing(stored));

    public static JsonElement Of(object? value) => JsonSerializer.SerializeToElement(value);

    /// <summary>The value of a column that holds JSON text; text that is no JSON stays text.</summary>
    public static JsonElement OfJsonText(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(text);
        }
        catch (JsonException)
        {
            return Of(text);
        }
    }

    private static bool IsNothing(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.False => true,
            JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()),
            JsonValueKind.Number => value.TryGetDecimal(out decimal number) && number == 0,
            JsonValueKind.Array => value.GetArrayLength() == 0,
            JsonValueKind.Object => !value.EnumerateObject().Any(),
            _ => false,
        };
}
