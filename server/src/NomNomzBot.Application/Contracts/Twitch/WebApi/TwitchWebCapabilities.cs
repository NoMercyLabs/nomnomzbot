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

namespace NomNomzBot.Application.Contracts.Twitch.WebApi;

/// <summary>The fixed list of chat capabilities built on Twitch's web API.</summary>
public static class TwitchWebCapabilities
{
    /// <summary>Choose the badge you wear in this channel's chat.</summary>
    public const string WornBadge = "worn_badge";

    public static readonly IReadOnlyList<string> All = [WornBadge];
}
