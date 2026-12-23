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

namespace NomNomzBot.Api.Hubs.Dtos;

/// <summary>
/// What a connection still receives of a channel after its person's access changed.
/// <paramref name="HasAccess"/> false means it receives nothing of that channel any more.
/// </summary>
public record ChannelAccessChangedDto(
    string BroadcasterId,
    IReadOnlyList<string> EventClasses,
    bool HasAccess
);
