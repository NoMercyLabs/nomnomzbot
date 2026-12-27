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
using System.Text.Json.Nodes;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// A saved alert was rendered with the choices of its own moment. This applies the choices of now before the
/// payload goes out again, so a person who opted out since is not named by a replay or a seed.
/// </summary>
public static class RenderedAlertPrivacy
{
    // The fields that say who a whole alert is about, in the wire names of the alert payloads.
    private static readonly string[] SubjectKeys = ["userId", "gifterId", "fromUserId"];

    /// <summary>
    /// The payload as it may be shown now: unchanged, without the hidden people in its contributor list, or null
    /// when the whole alert is about a hidden person.
    /// </summary>
    public static JsonElement? Shown(string payload, HiddenPeople hidden)
    {
        JsonElement saved = JsonSerializer.Deserialize<JsonElement>(payload);
        if (saved.ValueKind != JsonValueKind.Object)
            return saved;

        string platform = Text(saved, "provider") ?? AuthEnums.Platform.Twitch;
        if (SubjectKeys.Any(key => hidden.HasAccount(platform, Text(saved, key))))
            return null;

        if (
            !saved.TryGetProperty("topContributions", out JsonElement contributions)
            || contributions.ValueKind != JsonValueKind.Array
        )
            return saved;

        List<JsonElement> kept =
        [
            .. contributions
                .EnumerateArray()
                .Where(one => !hidden.HasAccount(platform, Text(one, "userId"))),
        ];
        if (kept.Count == contributions.GetArrayLength())
            return saved;

        if (JsonObject.Create(saved) is not { } changed)
            return null;

        changed["topContributions"] = JsonSerializer.SerializeToNode(kept);
        return JsonSerializer.SerializeToElement(changed);
    }

    private static string? Text(JsonElement source, string key)
    {
        if (
            source.ValueKind != JsonValueKind.Object
            || !source.TryGetProperty(key, out JsonElement value)
            || value.ValueKind != JsonValueKind.String
        )
            return null;

        return value.GetString();
    }
}
