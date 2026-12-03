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

namespace NomNomzBot.Infrastructure.Platform.Transport;

/// <summary>JSON options for reading what an external provider (Spotify, Twitch, YouTube, Kick, ...) sends.</summary>
public static class ProviderJson
{
    /// <summary>Web defaults (camelCase, case-insensitive) made tolerant of provider nulls.</summary>
    public static readonly JsonSerializerOptions Web = Tolerant(
        new JsonSerializerOptions(JsonSerializerDefaults.Web)
    );

    /// <summary>Makes a provider's own options tolerant of nulls, and returns them.</summary>
    public static JsonSerializerOptions Tolerant(JsonSerializerOptions options)
    {
        options.Converters.Add(new NullAsDefaultConverterFactory());

        return options;
    }
}
