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

using NomNomzBot.Domain.Commands.ValueObjects;

namespace NomNomzBot.Api.Hubs.Dtos;

/// <summary>The track a song request queued, or the music service's refusal code.</summary>
public record SongRequestOutcomeDto(
    bool Queued,
    string? RefusalCode,
    string? Title,
    string? Artist,
    string? Provider,
    int? Position,
    string? Url,
    string? ImageUrl
)
{
    public static SongRequestOutcomeDto From(SongRequestOutcome song) =>
        new(
            song.Queued,
            song.RefusalCode,
            song.Title,
            song.Artist,
            song.Provider,
            song.Position,
            song.Url,
            song.ImageUrl
        );
}
