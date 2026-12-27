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

using FluentAssertions;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Infrastructure.Community;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Platform.Pipeline;

/// <summary>A run that waits for its poll raids the winner, never a stranger called "nobody".</summary>
public sealed class WaitedEventDataTests
{
    private const string PollEnd = "channel.poll.end";

    private static Dictionary<string, string> EndedPoll(int firstVotes, int secondVotes) =>
        PollVariables.Ended(
            "poll-1",
            "Who next?",
            "completed",
            [new("c1", "streamer_one", firstVotes, 0), new("c2", "streamer_two", secondVotes, 0)]
        );

    [Theory]
    [InlineData(5, 2, "streamer_one", "winner")]
    [InlineData(5, 5, "", "tie")]
    [InlineData(0, 0, "", "no_votes")]
    public void The_next_step_reads_the_winner_only_when_there_is_one(
        int firstVotes,
        int secondVotes,
        string winner,
        string outcome
    )
    {
        Dictionary<string, string> values = WaitedEventData.For(
            PollEnd,
            EndedPoll(firstVotes, secondVotes)
        );

        values["poll.winner"].Should().Be(winner);
        values["event.poll.winner"].Should().Be(winner);
        values["poll.outcome"].Should().Be(outcome);
    }

    [Theory]
    [InlineData("poll-1", "active", true)]
    [InlineData("poll-2", "active", false)]
    [InlineData("poll-2", "completed", true)]
    public void The_end_of_another_poll_does_not_end_the_wait_for_an_open_poll(
        string runPollId,
        string runPollStatus,
        bool wakes
    )
    {
        Dictionary<string, string> runVariables = new()
        {
            ["poll.id"] = runPollId,
            ["poll.status"] = runPollStatus,
        };

        WaitedEventData.IsForRun(PollEnd, EndedPoll(5, 2), runVariables).Should().Be(wakes);
    }
}
