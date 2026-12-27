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

using System.Globalization;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.LiveEvents;

namespace NomNomzBot.Infrastructure.Community;

/// <summary>The <c>poll.*</c> values of a Twitch poll, the same for the end event and for the poll steps.</summary>
internal static class PollVariables
{
    public const string Id = "poll.id";
    public const string Status = "poll.status";
    public const string Winner = "poll.winner";
    public const string Outcome = "poll.outcome";
    public const string ActiveStatus = "active";

    private const string OutcomeWinner = "winner";
    private const string OutcomeTie = "tie";
    private const string OutcomeNoVotes = "no_votes";

    /// <summary>The values of an ended poll. A tie names <see cref="ChatPollLeaders.NoWinner"/> as winner.</summary>
    public static Dictionary<string, string> Ended(
        string id,
        string title,
        string status,
        IReadOnlyList<PollChoice> choices
    )
    {
        PollChoice? winner = ChatPollLeaders.WinnerOf(choices);
        int total = choices.Sum(choice => choice.Votes);
        string winnerPercentage = string.Empty;
        if (winner is not null)
            winnerPercentage = $" ({PollText.Percent(winner.Votes, total)})";
        // The lines say "Nobody voted" for an empty winner; a tie names nobody.
        string noWinner = total == 0 ? string.Empty : ChatPollLeaders.NoWinner;

        return new(StringComparer.OrdinalIgnoreCase)
        {
            [Id] = id,
            ["poll.title"] = title,
            [Status] = status,
            [Winner] = winner?.Title ?? noWinner,
            ["poll.winner.votes"] = winner?.Votes.ToString(CultureInfo.InvariantCulture) ?? "0",
            ["poll.winner.percentage"] = winnerPercentage,
            [Outcome] = OutcomeOf(winner, total),
            ["poll.results"] = string.Join(
                " | ",
                choices.Select(choice => ResultText(choice, total))
            ),
        };
    }

    /// <summary>The values the next steps of a run get after it ended <paramref name="poll"/>.</summary>
    public static Dictionary<string, string> EndedForRun(TwitchPoll poll)
    {
        Dictionary<string, string> variables = Ended(
            poll.Id,
            poll.Title,
            poll.Status.ToLowerInvariant(),
            [
                .. poll.Choices.Select(choice => new PollChoice(
                    choice.Id,
                    choice.Title,
                    choice.Votes,
                    choice.ChannelPointsVotes
                )),
            ]
        );
        ClearMissingWinner(variables);
        return variables;
    }

    /// <summary>The values of a poll that just started: the result of an earlier poll in the run is gone.</summary>
    public static Dictionary<string, string> Started(TwitchPoll poll)
    {
        Dictionary<string, string> variables = Ended(poll.Id, poll.Title, ActiveStatus, []);
        variables[Outcome] = string.Empty;
        return variables;
    }

    /// <summary>
    /// Empties the winner of a poll that has none. "nobody" is a word for a chat line, but it can also be a
    /// Twitch name, so a next step such as a raid must never get it.
    /// </summary>
    public static void ClearMissingWinner(IDictionary<string, string> variables)
    {
        if (variables.TryGetValue(Outcome, out string? outcome) && outcome != OutcomeWinner)
            variables[Winner] = string.Empty;
    }

    private static string OutcomeOf(PollChoice? winner, int total) =>
        (winner, total) switch
        {
            (not null, _) => OutcomeWinner,
            (null, 0) => OutcomeNoVotes,
            _ => OutcomeTie,
        };

    private static string ResultText(PollChoice choice, int total) =>
        (total == 0) switch
        {
            true => $"{choice.Title}: {choice.Votes}",
            false => $"{choice.Title}: {choice.Votes} ({PollText.Percent(choice.Votes, total)})",
        };
}
