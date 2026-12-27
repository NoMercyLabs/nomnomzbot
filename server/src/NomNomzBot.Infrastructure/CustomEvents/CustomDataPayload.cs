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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NomNomzBot.Infrastructure.CustomEvents;

/// <summary>How a feed message and the feed's field map are read; null means it cannot be read.</summary>
internal static class CustomDataPayload
{
    /// <summary>The largest payload a feed takes in; a larger one is refused whole, never cut.</summary>
    public const int MaxBytes = 64 * 1024;

    public static Dictionary<string, string>? ReadFieldMap(string fieldMapJson)
    {
        try
        {
            return JsonConvert.DeserializeObject<Dictionary<string, string>>(fieldMapJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static JObject? ReadObject(string payload)
    {
        try
        {
            return JObject.Parse(payload);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
