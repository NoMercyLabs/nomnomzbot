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

namespace NomNomzBot.Infrastructure.Community;

/// <summary>Who leads a chat poll. One leader is a winner, more than one is a tie.</summary>
internal static class ChatPollLeaders
{
    /// <summary>The 0-based positions of the options with the most votes; empty when nobody voted.</summary>
    public static IReadOnlyList<int> Of(IReadOnlyList<int> votes)
    {
        int top = votes.DefaultIfEmpty(0).Max();
        if (top == 0)
            return [];

        return [.. Enumerable.Range(0, votes.Count).Where(i => votes[i] == top)];
    }
}
