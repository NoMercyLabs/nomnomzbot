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

using NomNomzBot.Domain.Community.Events;

namespace NomNomzBot.Infrastructure.Community;

/// <summary>Who leads a poll, in chat or on Twitch. One leader is a winner, more than one is a tie.</summary>
internal static class ChatPollLeaders
{
    /// <summary>What a reply says in the place of the winner when a poll has none.</summary>
    public const string NoWinner = "nobody";

    /// <summary>The winner of a Twitch poll; null on a tie and when nobody voted.</summary>
    public static PollChoice? WinnerOf(IReadOnlyList<PollChoice> choices)
    {
        IReadOnlyList<int> leaders = Of([.. choices.Select(choice => choice.Votes)]);
        return leaders.Count switch
        {
            1 => choices[leaders[0]],
            _ => null,
        };
    }

    /// <summary>The 0-based positions of the options with the most votes; empty when nobody voted.</summary>
    public static IReadOnlyList<int> Of(IReadOnlyList<int> votes)
    {
        int top = votes.DefaultIfEmpty(0).Max();
        if (top == 0)
            return [];

        return [.. Enumerable.Range(0, votes.Count).Where(i => votes[i] == top)];
    }
}
