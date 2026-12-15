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

/// <summary>
/// Merges the video ids of several playlists into one fallback pool: each id appears once, in the order first seen,
/// and blank ids are dropped.
/// </summary>
public static class FallbackPoolBuilder
{
    public static IReadOnlyList<string> Build(IEnumerable<IReadOnlyList<string>> playlistVideoIds)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        List<string> pool = [];

        foreach (IReadOnlyList<string> playlist in playlistVideoIds)
        {
            foreach (string videoId in playlist)
            {
                if (string.IsNullOrWhiteSpace(videoId) || !seen.Add(videoId))
                    continue;

                pool.Add(videoId);
            }
        }

        return pool;
    }
}
