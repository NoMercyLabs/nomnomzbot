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

namespace NomNomzBot.Infrastructure.Music;

/// <summary>Who asked for the song that plays.</summary>
/// <param name="Name">The name for a reply; empty when that person was erased.</param>
/// <param name="OwnerKey">Their key in the fair queue.</param>
/// <param name="PersonId">The stored person; null when the bot does not know them.</param>
/// <param name="Platform">The platform the request came from; null when unknown.</param>
internal sealed record PlayingSongRequester(
    string Name,
    string OwnerKey,
    Guid? PersonId,
    string? Platform
);
