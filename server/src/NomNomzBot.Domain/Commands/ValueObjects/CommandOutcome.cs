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

namespace NomNomzBot.Domain.Commands.ValueObjects;

/// <summary>
/// What one command run did, as the run itself knows it: the effects it had (<see cref="CommandEffects"/>), the
/// failure when it broke (<see cref="CommandFailures"/>), the pipeline it ran and the song request result.
/// </summary>
public sealed record CommandOutcome
{
    /// <summary>What the run did, one CommandEffects value each; empty when it did nothing visible.</summary>
    public IReadOnlyList<string> Effects { get; init; } = [];

    /// <summary>Why the run broke; null when it did its work.</summary>
    public string? Failure { get; init; }

    /// <summary>The name of the pipeline the command ran; null when it ran none.</summary>
    public string? PipelineName { get; init; }

    /// <summary>The song request result; null when the command was not a song request.</summary>
    public SongRequestOutcome? SongRequest { get; init; }
}
