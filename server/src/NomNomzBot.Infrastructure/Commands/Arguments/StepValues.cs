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

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>The stored settings of one pipeline step, by name. Anything missing or misshapen reads as empty.</summary>
internal sealed class StepValues
{
    private readonly Dictionary<string, JsonElement> _values = new(
        StringComparer.OrdinalIgnoreCase
    );

    private StepValues(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
            return;

        foreach (JsonProperty property in element.EnumerateObject())
            _values[property.Name] = property.Value;
    }

    public IReadOnlyDictionary<string, JsonElement> All => _values;

    public static StepValues Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return new(default);

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return new(document.RootElement.Clone());
        }
        catch (JsonException)
        {
            // The engine cannot run a step it cannot parse either, so there is nothing to read.
            return new(default);
        }
    }

    public string? Text(string name) =>
        Element(name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public List<string> List(string name)
    {
        JsonElement value = Element(name);
        if (value.ValueKind != JsonValueKind.Array)
            return [];

        return [.. value.EnumerateArray().Select(item => item.ToString())];
    }

    public StepValues Object(string name) => new(Element(name));

    private JsonElement Element(string name) => _values.GetValueOrDefault(name);
}
