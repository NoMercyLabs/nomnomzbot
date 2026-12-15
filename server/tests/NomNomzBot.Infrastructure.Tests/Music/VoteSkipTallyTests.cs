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
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>Proves the vote-skip tally counts unique viewers per song and reports the threshold once.</summary>
public class VoteSkipTallyTests
{
    [Fact]
    public void Votes_Count_Up_Until_The_Threshold()
    {
        VoteSkipTally tally = new();

        VoteOutcome first = tally.Vote("song-1", "a", 3);
        VoteOutcome second = tally.Vote("song-1", "b", 3);

        first.Should().Be(new VoteOutcome(VoteResult.Counted, 1, 3));
        second.Should().Be(new VoteOutcome(VoteResult.Counted, 2, 3));
    }

    [Fact]
    public void The_Same_Viewer_Ignoring_Case_Is_Not_Counted_Twice()
    {
        VoteSkipTally tally = new();
        tally.Vote("song-1", "Viewer", 3);

        VoteOutcome repeat = tally.Vote("song-1", "VIEWER", 3);

        repeat.Should().Be(new VoteOutcome(VoteResult.AlreadyVoted, 1, 3));
    }

    [Fact]
    public void A_New_Song_Resets_The_Votes()
    {
        VoteSkipTally tally = new();
        tally.Vote("song-1", "a", 3);
        tally.Vote("song-1", "b", 3);

        VoteOutcome next = tally.Vote("song-2", "a", 3);

        next.Should().Be(new VoteOutcome(VoteResult.Counted, 1, 3));
    }

    [Fact]
    public void The_Threshold_Is_Reported_Exactly_Once()
    {
        VoteSkipTally tally = new();
        tally.Vote("song-1", "a", 2);

        VoteOutcome reached = tally.Vote("song-1", "b", 2);
        VoteOutcome after = tally.Vote("song-1", "c", 2);
        VoteOutcome repeat = tally.Vote("song-1", "b", 2);

        reached.Should().Be(new VoteOutcome(VoteResult.ThresholdReached, 2, 2));
        after.Should().Be(new VoteOutcome(VoteResult.Counted, 3, 2));
        repeat.Should().Be(new VoteOutcome(VoteResult.AlreadyVoted, 3, 2));
    }

    [Fact]
    public void A_Threshold_Below_One_Counts_As_One()
    {
        VoteSkipTally tally = new();

        VoteOutcome outcome = tally.Vote("song-1", "a", 0);

        outcome.Should().Be(new VoteOutcome(VoteResult.ThresholdReached, 1, 1));
    }

    [Fact]
    public void Reset_Clears_The_Votes_For_The_Same_Song()
    {
        VoteSkipTally tally = new();
        tally.Vote("song-1", "a", 2);

        tally.Reset();
        VoteOutcome outcome = tally.Vote("song-1", "a", 2);

        outcome.Should().Be(new VoteOutcome(VoteResult.Counted, 1, 2));
    }
}
