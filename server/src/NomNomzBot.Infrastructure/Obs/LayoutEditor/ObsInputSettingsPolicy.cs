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

namespace NomNomzBot.Infrastructure.Obs.LayoutEditor;

/// <summary>
/// Which input settings the visual editor may write: only the looks of text and color inputs, per kind. A setting
/// that can point at a file or an address (its key holds "url", "file" or "path") is never written, on any kind,
/// and a browser source is never changed here at all: its address carries the overlay token.
/// </summary>
public static class ObsInputSettingsPolicy
{
    private const string BrowserSourceKind = "browser_source";
    private const string FontKey = "font";

    private static readonly string[] ForbiddenKeyParts = ["url", "file", "path"];

    private static readonly Dictionary<string, HashSet<string>> AllowedKeys = new(
        StringComparer.Ordinal
    )
    {
        ["text_gdiplus"] =
        [
            "text",
            FontKey,
            "color",
            "opacity",
            "bk_color",
            "bk_opacity",
            "outline",
            "outline_color",
            "outline_size",
            "align",
            "valign",
            "extents",
            "extents_cx",
            "extents_cy",
        ],
        ["text_ft2_source"] =
        [
            "text",
            FontKey,
            "color1",
            "color2",
            "outline",
            "drop_shadow",
            "custom_width",
            "word_wrap",
        ],
        ["color_source"] = ["color", "width", "height"],
    };

    private static readonly HashSet<string> FontParts = ["face", "size", "style", "flags"];

    /// <summary>Why the settings may not be written to an input of <paramref name="inputKind"/>; null when they may.</summary>
    public static string? Check(string inputKind, IReadOnlyDictionary<string, JsonElement> settings)
    {
        if (settings.Count == 0)
            return "Give at least one setting.";

        string? pointing = settings.Keys.FirstOrDefault(PointsElsewhere);
        if (pointing is not null)
            return $"The setting \"{pointing}\" can point at a file or an address and is never written.";

        string kind = Unversioned(inputKind);
        if (kind == BrowserSourceKind)
            return "A browser source's settings carry its address and are never written here.";
        if (!AllowedKeys.TryGetValue(kind, out HashSet<string>? allowed))
            return $"Settings of a {kind} input cannot be changed here.";

        foreach ((string key, JsonElement value) in settings)
        {
            if (!allowed.Contains(key))
                return $"The setting \"{key}\" cannot be changed on a {kind} input.";
            if (!HasAllowedShape(key, value))
                return $"The setting \"{key}\" has a value of the wrong shape.";
        }
        return null;
    }

    /// <summary>The settings as plain values the OBS transport sends. Call only after <see cref="Check"/>.</summary>
    public static IReadOnlyDictionary<string, object?> ToObsValues(
        IReadOnlyDictionary<string, JsonElement> settings
    ) => settings.ToDictionary(pair => pair.Key, pair => ToObsValue(pair.Value));

    private static bool PointsElsewhere(string key) =>
        ForbiddenKeyParts.Any(part => key.Contains(part, StringComparison.OrdinalIgnoreCase));

    // OBS reports a versioned kind ("text_gdiplus_v3"); the allow-list names the kind without its version.
    private static string Unversioned(string inputKind)
    {
        int cut = inputKind.LastIndexOf("_v", StringComparison.Ordinal);
        bool versioned =
            cut > 0 && cut + 2 < inputKind.Length && inputKind[(cut + 2)..].All(char.IsAsciiDigit);
        return versioned ? inputKind[..cut] : inputKind;
    }

    private static bool HasAllowedShape(string key, JsonElement value) =>
        key switch
        {
            FontKey => value.ValueKind == JsonValueKind.Object
                && value
                    .EnumerateObject()
                    .All(part => FontParts.Contains(part.Name) && IsScalar(part.Value)),
            _ => IsScalar(value),
        };

    private static bool IsScalar(JsonElement value) =>
        value.ValueKind
            is JsonValueKind.String
                or JsonValueKind.Number
                or JsonValueKind.True
                or JsonValueKind.False;

    private static object? ToObsValue(JsonElement value) =>
        value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number when value.TryGetInt64(out long whole) => whole,
            JsonValueKind.Number => value.GetDouble(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Object => value
                .EnumerateObject()
                .ToDictionary(part => part.Name, part => ToObsValue(part.Value)),
            _ => null,
        };
}
