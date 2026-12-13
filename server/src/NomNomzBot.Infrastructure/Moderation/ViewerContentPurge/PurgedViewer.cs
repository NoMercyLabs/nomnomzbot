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

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// The viewer a ban (or an opted-in timeout) removes content for: the channel, the platform id, and the two
/// names a request can carry (a song request stores the name as typed in chat, a login or a display name).
/// </summary>
public sealed record PurgedViewer(
    Guid BroadcasterId,
    string Provider,
    string UserId,
    string DisplayName,
    string? Login,
    string ModeratorUserId
)
{
    /// <summary>Every distinct name this viewer can appear under, for places that store a name.</summary>
    public IReadOnlyList<string> Names =>
        [
            .. new[] { Login, DisplayName }
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name!)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
}
