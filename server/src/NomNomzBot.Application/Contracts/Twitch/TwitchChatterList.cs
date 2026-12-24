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

using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Application.Contracts.Twitch;

/// <summary>
/// Everyone in a channel's chat, read page by page. <paramref name="Failure"/> is the page that broke the
/// read off; the chatters before it are still here.
/// </summary>
public sealed record TwitchChatterList(
    IReadOnlyList<TwitchChatter> Chatters,
    int Total,
    Result<TwitchPage<TwitchChatter>>? Failure
);
