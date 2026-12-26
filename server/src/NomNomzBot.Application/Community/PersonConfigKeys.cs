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

using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Application.Community;

/// <summary>
/// The channel settings that belong to one person: the trust level and the ban record. A Twitch person keeps
/// <c>trust:{id}</c>; anybody else has the platform in the key, because platforms hand out the same numbers.
/// </summary>
public static class PersonConfigKeys
{
    public const string TrustPrefix = "trust:";
    public const string BanPrefix = "ban:";

    public static string Trust(string platform, string id) => KeyOf(TrustPrefix, platform, id);

    public static string Ban(string platform, string id) => KeyOf(BanPrefix, platform, id);

    /// <summary>The person a key belongs to.</summary>
    public static (string Platform, string Id) AccountOf(string key)
    {
        string[] parts = key.Split(':');
        return parts.Length switch
        {
            2 => (AuthEnums.Platform.Twitch, parts[1]),
            _ => (parts[1], parts[2]),
        };
    }

    private static string KeyOf(string prefix, string platform, string id) =>
        platform == AuthEnums.Platform.Twitch ? $"{prefix}{id}" : $"{prefix}{platform}:{id}";
}
