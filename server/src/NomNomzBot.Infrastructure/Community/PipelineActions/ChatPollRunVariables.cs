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

using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Community.Dtos;

namespace NomNomzBot.Infrastructure.Community.PipelineActions;

/// <summary>What a run knows about its chat poll: which one it is and, once it is closed, how it ended.</summary>
internal static class ChatPollRunVariables
{
    public const string Id = "chat_poll.id";
    public const string Winner = "chat_poll.winner";
    public const string Outcome = "chat_poll.outcome";
    public const string Results = "chat_poll.results";

    /// <summary>Remembers the new poll and forgets the result of an earlier one in the same run.</summary>
    public static void Started(PipelineExecutionContext ctx, ChatPollDto poll)
    {
        ctx.Variables[Id] = poll.Id.ToString();
        ctx.Variables[Winner] = string.Empty;
        ctx.Variables[Outcome] = string.Empty;
        ctx.Variables[Results] = string.Empty;
    }

    /// <summary>The winner stays empty on a tie and without votes, so a next step never acts on a made-up name.</summary>
    public static void Ended(PipelineExecutionContext ctx, ChatPollDto poll)
    {
        IReadOnlyList<int> leaders = ChatPollLeaders.Of([
            .. poll.Options.Select(option => option.Votes),
        ]);
        ctx.Variables[Id] = poll.Id.ToString();
        ctx.Variables[Winner] = leaders.Count switch
        {
            1 => poll.Options[leaders[0]].Label,
            _ => string.Empty,
        };
        ctx.Variables[Outcome] = leaders.Count switch
        {
            0 => "no_votes",
            1 => "winner",
            _ => "tie",
        };
        ctx.Variables[Results] = string.Join(
            ", ",
            poll.Options.Select(option => $"{option.Label}: {option.Votes}")
        );
    }
}
