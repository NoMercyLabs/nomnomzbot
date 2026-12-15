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
using NomNomzBot.Application.Obs.Dtos;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>
/// Turns the <c>sceneItems</c> array of an obs-websocket v5 <c>GetSceneItemList</c> or
/// <c>GetGroupSceneItemList</c> answer into layout items, and the <c>filters</c> array of a
/// <c>GetSourceFilterList</c> answer into filters. Pure: group children and filters are filled in by the caller.
/// It also reads name arrays and settings objects. An answer that is not a JSON array reads as an empty list.
/// </summary>
public static class ObsSceneLayoutParser
{
    private const string NoBounds = "OBS_BOUNDS_NONE";
    private const string NormalBlend = "OBS_BLEND_NORMAL";

    public static List<ObsLayoutItemDto> ParseItems(string itemsJson) =>
        ParseArray(itemsJson, ParseItem);

    public static List<ObsFilterDto> ParseFilters(string filtersJson) =>
        ParseArray(filtersJson, ParseFilter);

    public static List<string> ParseNames(string namesJson) =>
        [.. ParseArray(namesJson, ParseName).OfType<string>()];

    /// <summary>A settings object as OBS sent it; null when the text is not a JSON object.</summary>
    public static JsonElement? ParseSettings(string settingsJson)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(settingsJson);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? doc.RootElement.Clone()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The CSS color of a color source's settings. OBS stores <c>color</c> as an unsigned ABGR integer (alpha in the
    /// top byte, red in the lowest). The answer is <c>#rrggbb</c> for an opaque color and <c>#rrggbbaa</c> otherwise;
    /// null when the settings hold no color.
    /// </summary>
    public static string? ParseCssColor(string settingsJson)
    {
        if (
            ParseSettings(settingsJson) is not { } settings
            || Field(settings, "color", JsonValueKind.Number)
                is not { ValueKind: JsonValueKind.Number } color
            || !color.TryGetUInt32(out uint abgr)
        )
            return null;

        uint red = abgr & 0xFF;
        uint green = (abgr >> 8) & 0xFF;
        uint blue = (abgr >> 16) & 0xFF;
        uint alpha = abgr >> 24;
        return alpha switch
        {
            0xFF => $"#{red:x2}{green:x2}{blue:x2}",
            _ => $"#{red:x2}{green:x2}{blue:x2}{alpha:x2}",
        };
    }

    private static string? ParseName(JsonElement name) =>
        name.ValueKind == JsonValueKind.String ? name.GetString() : null;

    private static List<T> ParseArray<T>(string json, Func<JsonElement, T> parse)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return [];
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return [];

            return [.. doc.RootElement.EnumerateArray().Select(parse)];
        }
    }

    private static ObsFilterDto ParseFilter(JsonElement filter) =>
        new(
            Text(filter, "filterName") ?? "",
            Text(filter, "filterKind") ?? "",
            Flag(filter, "filterEnabled"),
            (int)Number(filter, "filterIndex")
        );

    private static ObsLayoutItemDto ParseItem(JsonElement item)
    {
        bool isGroup = Flag(item, "isGroup");
        JsonElement transform = item.TryGetProperty(
            "sceneItemTransform",
            out JsonElement found
        ) switch
        {
            true => found,
            false => default,
        };
        return new(
            (int)Number(item, "sceneItemId"),
            Text(item, "sourceName") ?? "",
            isGroup ? null : Text(item, "inputKind"),
            isGroup,
            Flag(item, "sceneItemEnabled"),
            Flag(item, "sceneItemLocked"),
            Text(item, "sceneItemBlendMode") ?? NormalBlend,
            ParseTransform(transform),
            null,
            Filters: []
        );
    }

    private static ObsItemTransformDto ParseTransform(JsonElement t) =>
        new(
            Number(t, "positionX"),
            Number(t, "positionY"),
            Number(t, "scaleX", 1),
            Number(t, "scaleY", 1),
            Number(t, "rotation"),
            (int)Number(t, "alignment", 5),
            Text(t, "boundsType") ?? NoBounds,
            (int)Number(t, "boundsAlignment"),
            Number(t, "boundsWidth"),
            Number(t, "boundsHeight"),
            Number(t, "cropLeft"),
            Number(t, "cropTop"),
            Number(t, "cropRight"),
            Number(t, "cropBottom"),
            Number(t, "sourceWidth"),
            Number(t, "sourceHeight"),
            Number(t, "width"),
            Number(t, "height")
        );

    // A missing property, or a property of another kind than asked for, reads as "no value".
    private static JsonElement Field(JsonElement el, string name, JsonValueKind kind)
    {
        if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty(name, out JsonElement value))
            return default;

        return value.ValueKind == kind ? value : default;
    }

    private static double Number(JsonElement el, string name, double fallback = 0) =>
        Field(el, name, JsonValueKind.Number) switch
        {
            { ValueKind: JsonValueKind.Number } value => value.GetDouble(),
            _ => fallback,
        };

    private static bool Flag(JsonElement el, string name) =>
        Field(el, name, JsonValueKind.True).ValueKind == JsonValueKind.True;

    private static string? Text(JsonElement el, string name) =>
        Field(el, name, JsonValueKind.String) switch
        {
            { ValueKind: JsonValueKind.String } value => value.GetString(),
            _ => null,
        };
}
