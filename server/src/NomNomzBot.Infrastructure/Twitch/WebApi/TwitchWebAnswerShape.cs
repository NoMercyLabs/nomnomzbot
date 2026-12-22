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

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <summary>
/// Checks a web-API answer against the fields its catalogue entry expects. An extra field is fine; a missing
/// expected field, or a list or object where the path needs another kind, means Twitch changed the call.
/// </summary>
public static class TwitchWebAnswerShape
{
    private const string ListMarker = "[]";

    public static bool Matches(JsonElement data, IReadOnlyList<string> expectedPaths) =>
        expectedPaths.All(path => HoldsPath(data, path.Split('.')));

    private static bool HoldsPath(JsonElement node, ReadOnlySpan<string> segments)
    {
        if (node.ValueKind != JsonValueKind.Object)
            return false;

        string segment = segments[0];
        bool isList = segment.EndsWith(ListMarker, StringComparison.Ordinal);
        string name = isList ? segment[..^ListMarker.Length] : segment;
        if (!node.TryGetProperty(name, out JsonElement child))
            return false;

        ReadOnlySpan<string> rest = segments[1..];
        if (isList)
            return child.ValueKind == JsonValueKind.Array && EveryItemHolds(child, rest.ToArray());

        return rest.IsEmpty || HoldsPath(child, rest);
    }

    private static bool EveryItemHolds(JsonElement list, string[] rest) =>
        rest.Length == 0 || list.EnumerateArray().All(item => HoldsPath(item, rest));
}
