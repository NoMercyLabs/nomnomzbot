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

/// <summary>The named calls in the web-API catalogue. A caller can only pick one of these.</summary>
public enum TwitchWebOperation
{
    /// <summary>Read the badges the person may wear in the channel and the one they wear now.</summary>
    ReadBadgeChoice,

    /// <summary>Wear one badge in the channel.</summary>
    SelectBadge,
}
