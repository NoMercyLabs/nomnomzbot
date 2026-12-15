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

    // The color a new color source has in OBS (light gray, opaque), as an ABGR integer.
    private const uint DefaultColorAbgr = 0xFFD1D1D1;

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
    /// The inputs of a <c>GetInputList</c> answer by name and kind. An entry without a name is left out; a missing
    /// kind reads as an empty one.
    /// </summary>
    public static List<(string Name, string Kind)> ParseInputs(string inputsJson) =>
        [
            .. ParseArray(
                    inputsJson,
                    input => (Name: Text(input, "inputName"), Kind: Text(input, "inputKind"))
                )
                .Where(input => input.Name is not null)
                .Select(input => (input.Name!, input.Kind ?? "")),
        ];

    /// <summary>
    /// A browser source's address and whether OBS unloads the page while it is hidden (<c>shutdown</c>). False when
    /// the settings are not a JSON object or hold no text under <c>url</c> (a local file source holds none, and a
    /// <c>url</c> of another type is not an address), so the source is not a page the bot can match.
    /// </summary>
    public static bool TryReadBrowserSettings(
        string? settingsJson,
        out string url,
        out bool shutdownWhenHidden
    )
    {
        url = "";
        shutdownWhenHidden = false;
        if (
            string.IsNullOrWhiteSpace(settingsJson)
            || ParseSettings(settingsJson) is not { } settings
            || Text(settings, "url") is not { } address
            || string.IsNullOrWhiteSpace(address)
        )
            return false;

        url = address;
        shutdownWhenHidden = Flag(settings, "shutdown");
        return true;
    }

    /// <summary>
    /// The CSS color of a color source's settings. OBS stores <c>color</c> as an unsigned ABGR integer (alpha in the
    /// top byte, red in the lowest). OBS leaves a setting that still holds its default out of
    /// <c>GetInputSettings</c>, so settings without a <c>color</c> key read as OBS's default color. The answer is
    /// <c>#rrggbb</c> for an opaque color and <c>#rrggbbaa</c> otherwise; null when the settings are not an object
    /// or hold a <c>color</c> that is not a color number.
    /// </summary>
    public static string? ParseCssColor(string settingsJson)
    {
        if (ParseSettings(settingsJson) is not { } settings)
            return null;

        uint abgr = DefaultColorAbgr;
        if (settings.TryGetProperty("color", out JsonElement color))
            if (color.ValueKind != JsonValueKind.Number || !color.TryGetUInt32(out abgr))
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
