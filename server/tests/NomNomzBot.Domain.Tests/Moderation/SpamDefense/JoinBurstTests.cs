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
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Domain.Tests.Moderation.SpamDefense;

public class JoinBurstTests
{
    [Fact]
    public void Joins_exactly_at_baseline_times_factor_are_a_burst()
    {
        LockdownWindow.IsJoinBurst(40, 10, 4).Should().BeTrue();
    }

    [Fact]
    public void Joins_one_under_baseline_times_factor_are_not_a_burst()
    {
        LockdownWindow.IsJoinBurst(39, 10, 4).Should().BeFalse();
    }

    [Fact]
    public void Zero_baseline_is_judged_on_the_floor_alone()
    {
        LockdownWindow.IsJoinBurst(LockdownWindow.JoinBurstFloor, 0, 4).Should().BeTrue();
        LockdownWindow.IsJoinBurst(LockdownWindow.JoinBurstFloor - 1, 0, 4).Should().BeFalse();
    }

    [Fact]
    public void Factor_one_trips_at_the_baseline_but_never_below_the_floor()
    {
        LockdownWindow.IsJoinBurst(20, 20, 1).Should().BeTrue();
        LockdownWindow.IsJoinBurst(3, 3, 1).Should().BeFalse();
    }
}
