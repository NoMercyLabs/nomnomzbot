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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>Reads the variables JSON a stored <c>ChannelEvent</c> keeps in its <c>Data</c> column.</summary>
internal static class EventVariables
{
    // The variables JSON stores every value as text; read a number or a string alike.
    public static string? ReadString(JsonElement root, string key) =>
        root.TryGetProperty(key, out JsonElement value) switch
        {
            true => value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False =>
                    value.GetRawText(),
                _ => null,
            },
            false => null,
        };

    /// <summary>A whole number kept as a number or as text; 0 when the key holds neither.</summary>
    public static int ReadInt(JsonElement root, string key) =>
        int.TryParse(
            ReadString(root, key),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out int value
        ) switch
        {
            true => value,
            false => 0,
        };

    /// <summary>
    /// Whether a stored cheer holds Twitch bits. A Kick gift and a Super Chat are stored as a cheer too. A row
    /// without a platform is a Twitch row.
    /// </summary>
    public static bool IsBits(JsonElement root) =>
        ReadString(root, "provider") is null or AuthEnums.Platform.Twitch;
}
