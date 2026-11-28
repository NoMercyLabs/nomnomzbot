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

using System.Collections.Concurrent;

namespace NomNomzBot.Infrastructure.Games;

/// <summary>
/// Remembers when a streamer was last warned that a game cannot start, per channel, game and reason, so a
/// stream of viewer joins against a blocked overlay produces one warning per window, not one per join.
/// </summary>
public sealed class LiveGameBlockedWarnings(TimeProvider clock)
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<(Guid, string, string), DateTimeOffset> _last = new();

    /// <summary>True when the warning should be sent now (and records it); false inside the window.</summary>
    public bool TryClaim(Guid broadcasterId, string gameName, string code)
    {
        DateTimeOffset now = clock.GetUtcNow();
        bool claimed = false;
        _last.AddOrUpdate(
            (broadcasterId, gameName, code),
            _ =>
            {
                claimed = true;
                return now;
            },
            (_, previous) =>
            {
                if (now - previous < Window)
                    return previous;
                claimed = true;
                return now;
            }
        );
        return claimed;
    }
}
