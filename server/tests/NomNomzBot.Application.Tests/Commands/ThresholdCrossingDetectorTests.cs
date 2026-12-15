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
using NomNomzBot.Application.Commands.Services;

namespace NomNomzBot.Application.Tests.Commands;

public sealed class ThresholdCrossingDetectorTests
{
    [Fact]
    public void A_climb_in_steps_crosses_the_threshold_exactly_once()
    {
        ThresholdCrossingDetector.Crossed(0, 3, 5).Should().BeFalse();
        ThresholdCrossingDetector.Crossed(3, 5, 5).Should().BeTrue();
        ThresholdCrossingDetector.Crossed(5, 7, 5).Should().BeFalse();
    }

    [Fact]
    public void A_jump_over_the_threshold_counts_as_a_crossing()
    {
        ThresholdCrossingDetector.Crossed(0, 9, 5).Should().BeTrue();
    }

    [Fact]
    public void A_downward_move_or_no_move_never_crosses()
    {
        ThresholdCrossingDetector.Crossed(9, 2, 5).Should().BeFalse();
        ThresholdCrossingDetector.Crossed(6, 6, 5).Should().BeFalse();
        ThresholdCrossingDetector.Crossed(5, 5, 5).Should().BeFalse();
    }

    [Fact]
    public void After_a_reset_the_threshold_can_be_crossed_again()
    {
        ThresholdCrossingDetector.Crossed(3, 5, 5).Should().BeTrue();
        ThresholdCrossingDetector.Crossed(5, 0, 5).Should().BeFalse();
        ThresholdCrossingDetector.Crossed(0, 5, 5).Should().BeTrue();
    }

    [Fact]
    public void CrossedAll_returns_only_the_thresholds_passed_in_this_move()
    {
        IReadOnlyList<long> result = ThresholdCrossingDetector.CrossedAll(3, 12, [1, 5, 10, 20]);

        result.Should().Equal(5L, 10L);
    }
}
