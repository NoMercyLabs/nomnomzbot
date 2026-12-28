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

namespace NomNomzBot.Application.Music.Services;

/// <summary>Who asked for a song, read from the stored request.</summary>
/// <param name="Name">The display name; the platform id when the person is not stored.</param>
/// <param name="PersonId">The stored person; null when the bot does not know them.</param>
/// <param name="Platform">The platform the request came from.</param>
public sealed record StoredSongRequester(string Name, Guid? PersonId, string Platform);
