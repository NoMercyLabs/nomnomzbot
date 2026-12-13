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

namespace NomNomzBot.Domain.Stream.AdScheduler;

/// <summary>Which streaming platforms let the bot snooze or start ads. Only Twitch has an ads API in our SDKs.</summary>
public static class AdControlSupport
{
    /// <summary>Every streaming platform the product lists, in display order.</summary>
    public static readonly IReadOnlyList<string> Platforms =
    [
        AuthEnums.Platform.Twitch,
        AuthEnums.Platform.Kick,
        AuthEnums.Platform.YouTube,
        "x",
    ];

    public static bool IsSupported(string platform) => platform == AuthEnums.Platform.Twitch;
}
