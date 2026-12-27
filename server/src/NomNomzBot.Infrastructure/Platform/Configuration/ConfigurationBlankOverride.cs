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

using Microsoft.Extensions.Configuration;

namespace NomNomzBot.Infrastructure.Platform.Configuration;

/// <summary>Lets a shipped value survive an empty override of the same key.</summary>
public static class ConfigurationBlankOverride
{
    // Compose passes an unset TWITCH_CLIENT_ID as an empty value, which would hide the shipped one.
    public static void IgnoreBlankOverride(this IConfigurationRoot configuration, string key)
    {
        if (!string.IsNullOrWhiteSpace(configuration[key]))
            return;

        foreach (IConfigurationProvider provider in configuration.Providers.Reverse())
        {
            if (provider.TryGet(key, out string? value) && !string.IsNullOrWhiteSpace(value))
            {
                configuration[key] = value;
                return;
            }
        }
    }
}
