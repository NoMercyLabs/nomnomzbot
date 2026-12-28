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

/// <summary>
/// One person who can have songs in the queue. Two people on two platforms can carry one name, so the
/// stored person decides, and a name only counts for a request that has no stored person.
/// </summary>
/// <param name="PersonId">The stored person; null when the bot does not know them.</param>
/// <param name="Names">The names a request without a stored person can carry for them.</param>
public sealed record SongRequester(Guid? PersonId, IReadOnlyList<string> Names)
{
    /// <summary>Whether this person asked for the request with that stored person and that name.</summary>
    public bool Asked(Guid? requesterUserId, string? requestedBy) =>
        requesterUserId switch
        {
            null => !string.IsNullOrWhiteSpace(requestedBy)
                && Names.Contains(requestedBy, StringComparer.OrdinalIgnoreCase),
            Guid asker => asker == PersonId,
        };
}
