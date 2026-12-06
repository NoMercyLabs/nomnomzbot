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

using System.Text.Json.Nodes;

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// The named field changes that make a test-event variant out of the official sample. A rule applies to an event
/// only when the sample already has every field the rule changes, holding the same kind of value, so a variant is
/// always the official sample with some of its own fields changed and never a new shape.
/// </summary>
internal static class TestEventVariantRules
{
    /// <summary>The most extra variants one event gets.</summary>
    public const int MaxExtraVariants = 4;

    /// <summary>One variant: its id, the field values it sets (given the event type) and an optional extra check.</summary>
    public sealed record Rule(
        string Id,
        Func<string, JsonObject, JsonObject> Changes,
        Func<JsonObject, bool>? Guard = null
    );

    private static readonly string[] TierCodes = ["1000", "2000", "3000"];

    public static readonly IReadOnlyList<Rule> All =
    [
        new("tier_2", (_, _) => new() { ["tier"] = "2000" }, HasTierCode),
        new("tier_3", (_, _) => new() { ["tier"] = "3000" }, HasTierCode),
        new("gift_5", (_, _) => new() { ["giftCount"] = 5 }),
        new("gift_50_tier_3", (_, _) => new() { ["giftCount"] = 50, ["tier"] = "3000" }),
        new("bits_100", (_, _) => new() { ["bits"] = 100 }),
        new("bits_10000", (_, _) => new() { ["bits"] = 10000 }),
        new("viewers_1", (_, _) => new() { ["viewerCount"] = 1 }),
        new("viewers_500", (_, _) => new() { ["viewerCount"] = 500 }),
        new("months_1", (_, _) => new() { ["cumulativeMonths"] = 1 }),
        new("months_36", (_, _) => new() { ["cumulativeMonths"] = 36, ["streakMonths"] = 12 }),
        new("anonymous", (_, _) => new() { ["isAnonymous"] = true }),
        new(
            "emotes",
            (_, sample) =>
                new()
                {
                    ["message"] = "Kappa that was amazing Kappa",
                    ["fragments"] = new JsonArray(
                        Fragment(sample, ("type", "emote"), ("text", "Kappa"), ("emoteId", "25")),
                        Fragment(sample, ("type", "text"), ("text", " that was amazing ")),
                        Fragment(sample, ("type", "emote"), ("text", "Kappa"), ("emoteId", "25"))
                    ),
                },
            HasFragments
        ),
        new(
            "other_viewer",
            (eventType, _) =>
            {
                (string displayName, string login) = TestViewerNames.For(eventType);
                return new() { ["userDisplayName"] = displayName, ["userLogin"] = login };
            }
        ),
    ];

    /// <summary>The variant of <paramref name="sample"/> the rule makes, or null when the rule does not fit the event.</summary>
    public static JsonObject? Apply(Rule rule, string eventType, JsonObject sample)
    {
        if (rule.Guard is not null && !rule.Guard(sample))
            return null;

        JsonObject changes = rule.Changes(eventType, sample);
        JsonObject variant = (JsonObject)sample.DeepClone();
        bool changed = false;
        foreach (KeyValuePair<string, JsonNode?> change in changes)
        {
            if (!SameKind(sample[change.Key], change.Value))
                return null;
            changed |= !JsonNode.DeepEquals(sample[change.Key], change.Value);
            variant[change.Key] = change.Value!.DeepClone();
        }
        return changed ? variant : null;
    }

    private static bool SameKind(JsonNode? current, JsonNode? replacement) =>
        current is not null
        && replacement is not null
        && current.GetValueKind() == replacement.GetValueKind();

    private static bool HasFragments(JsonObject sample) =>
        sample["fragments"] is JsonArray { Count: > 0 } fragments && fragments[0] is JsonObject;

    // A fragment is the official sample's own first fragment with named fields changed, so it keeps every
    // field the official fragment shape has.
    private static JsonObject Fragment(
        JsonObject sample,
        params (string Field, string Value)[] changes
    )
    {
        JsonObject fragment = (JsonObject)((JsonArray)sample["fragments"]!)[0]!.DeepClone();
        foreach ((string field, string value) in changes)
            fragment[field] = value;
        return fragment;
    }

    private static bool HasTierCode(JsonObject sample) =>
        sample["tier"] is JsonValue value
        && value.TryGetValue(out string? tier)
        && TierCodes.Contains(tier, StringComparer.Ordinal);
}
