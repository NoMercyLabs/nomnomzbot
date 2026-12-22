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

using NomNomzBot.Application.Contracts.Twitch.WebApi;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <summary>
/// One entry of the web-API catalogue: the capability it serves, the full query text, and the fields the
/// answer must hold under <c>data</c>. A path segment ending in <c>[]</c> is a list whose every item must
/// hold the rest of the path. The last segment must exist; its value may be null.
/// </summary>
public sealed record TwitchWebOperationDefinition(
    TwitchWebOperation Operation,
    string Capability,
    string Query,
    IReadOnlyList<string> ExpectedPaths,
    bool GuardedByBrowserCheck
);
