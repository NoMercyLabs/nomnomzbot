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
using System.Text.Json;

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// The JSON of one <c>ChannelEvents</c> row. The alert handlers store every value as text under template keys
/// (<c>user.id</c>), the journal fold stores typed values (<c>userId</c>): one read asks for both names.
/// </summary>
internal sealed class ChannelEventData
{
    private readonly Dictionary<string, JsonElement> _values = new(
        StringComparer.OrdinalIgnoreCase
    );

    private ChannelEventData(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return;

        foreach (JsonProperty property in root.EnumerateObject())
            _values[property.Name] = property.Value.Clone();
    }

    /// <summary>A row without data, or with data that is not JSON, reads as one without facts.</summary>
    public static ChannelEventData Parse(string? json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json ?? "{}");
            return new(document.RootElement);
        }
        catch (JsonException)
        {
            return new(default(JsonElement));
        }
    }

    /// <summary>The first of these keys that holds words, or null.</summary>
    public string? Text(params string[] keys) =>
        keys.Select(TextOf).FirstOrDefault(text => !string.IsNullOrWhiteSpace(text));

    /// <summary>The first of these keys that holds a whole number, or null.</summary>
    public int? Number(params string[] keys) => keys.Select(NumberOf).FirstOrDefault(IsKnown);

    /// <summary>True when one of these keys holds true.</summary>
    public bool Flag(params string[] keys) =>
        keys.Any(key => bool.TryParse(TextOf(key), out bool flag) && flag);

    private static bool IsKnown(int? number) => number is not null;

    private int? NumberOf(string key)
    {
        if (int.TryParse(TextOf(key), CultureInfo.InvariantCulture, out int number))
            return number;

        return null;
    }

    private string? TextOf(string key)
    {
        if (!_values.TryGetValue(key, out JsonElement value))
            return null;

        return value.ValueKind == JsonValueKind.Null ? null : value.ToString();
    }
}
