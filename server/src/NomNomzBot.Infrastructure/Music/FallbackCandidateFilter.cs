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

/// <summary>A fallback song candidate: its id and, when known, its length.</summary>
public sealed record FallbackCandidate(string Id, TimeSpan? Length);

/// <summary>
/// Drops fallback candidates that are longer than the cap or already in the queue. A candidate with an
/// unknown length is kept. Input order is preserved.
/// </summary>
public static class FallbackCandidateFilter
{
    public static IReadOnlyList<FallbackCandidate> Apply(
        IReadOnlyList<FallbackCandidate> candidates,
        TimeSpan? maxLength,
        ISet<string> queuedIds
    )
    {
        return candidates
            .Where(c => !queuedIds.Contains(c.Id) && !ExceedsCap(c, maxLength))
            .ToList();
    }

    private static bool ExceedsCap(FallbackCandidate candidate, TimeSpan? maxLength)
    {
        return maxLength.HasValue
            && candidate.Length.HasValue
            && candidate.Length.Value > maxLength.Value;
    }
}
