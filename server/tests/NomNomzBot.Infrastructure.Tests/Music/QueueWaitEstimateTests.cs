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

/// <summary>
/// Proves the queue position and the wait estimate: the current song adds only its remainder, and unknown lengths use the average.
/// </summary>
public class QueueWaitEstimateTests
{
    private static readonly TimeSpan Average = TimeSpan.FromMinutes(3);

    [Fact]
    public void Estimate_EmptyQueue_IsPositionOneAndWaitsForTheCurrentRemainder()
    {
        (int position, TimeSpan wait) = QueueWaitEstimate.Estimate(
            [],
            TimeSpan.FromSeconds(90),
            Average
        );

        position.Should().Be(1);
        wait.Should().Be(TimeSpan.FromSeconds(90));
    }

    [Fact]
    public void Estimate_AddsKnownLengthsAndUsesAverageForUnknown()
    {
        (int position, TimeSpan wait) = QueueWaitEstimate.Estimate(
            [TimeSpan.FromMinutes(2), null, TimeSpan.FromSeconds(30)],
            TimeSpan.FromMinutes(1),
            Average
        );

        position.Should().Be(4);
        wait.Should().Be(TimeSpan.FromMinutes(1 + 2 + 3) + TimeSpan.FromSeconds(30));
    }

    [Fact]
    public void Estimate_NegativeRemainder_CountsAsZero()
    {
        (int position, TimeSpan wait) = QueueWaitEstimate.Estimate(
            [TimeSpan.FromMinutes(2)],
            TimeSpan.FromSeconds(-5),
            Average
        );

        position.Should().Be(2);
        wait.Should().Be(TimeSpan.FromMinutes(2));
    }

    [Theory]
    [InlineData(0, "under a minute")]
    [InlineData(59, "under a minute")]
    [InlineData(60, "about 1 min")]
    [InlineData(239, "about 4 min")]
    [InlineData(3540, "about 59 min")]
    [InlineData(3600, "about 1 h")]
    [InlineData(3900, "about 1 h 5 min")]
    [InlineData(7260, "about 2 h 1 min")]
    public void FormatWait_GivesTheExpectedText(int seconds, string expected)
    {
        QueueWaitEstimate.FormatWait(TimeSpan.FromSeconds(seconds)).Should().Be(expected);
    }
}
