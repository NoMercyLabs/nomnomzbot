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
/// Matches a song title against a streamer's blocked words and tags. A plain word matches only as a
/// whole word (so "ass" does not hit "class"); an entry written as a tag, like "[live]" or "(8d audio)",
/// matches that exact bracketed text. Matching ignores case.
/// </summary>
public static class SongTitleBlocklist
{
    /// <summary>Returns the first listed entry that hits the title, or null when none does.</summary>
    public static string? FirstHit(string title, IReadOnlyCollection<string> blockedWords)
    {
        if (string.IsNullOrWhiteSpace(title))
            return null;

        foreach (string entry in blockedWords)
        {
            string trimmed = entry?.Trim() ?? string.Empty;
            if (trimmed.Length == 0)
                continue;

            if (Contains(title, trimmed))
                return trimmed;
        }

        return null;
    }

    private static bool Contains(string title, string entry)
    {
        bool needsStartBoundary = char.IsLetterOrDigit(entry[0]);
        bool needsEndBoundary = char.IsLetterOrDigit(entry[^1]);

        int from = 0;
        while (from <= title.Length - entry.Length)
        {
            int at = title.IndexOf(entry, from, StringComparison.OrdinalIgnoreCase);
            if (at < 0)
                return false;

            int end = at + entry.Length;
            bool startOk = !needsStartBoundary || at == 0 || !char.IsLetterOrDigit(title[at - 1]);
            bool endOk =
                !needsEndBoundary || end == title.Length || !char.IsLetterOrDigit(title[end]);
            if (startOk && endOk)
                return true;

            from = at + 1;
        }

        return false;
    }
}
