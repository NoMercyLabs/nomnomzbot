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

/// <summary>Proves the fallback filter keeps exactly the candidates within the cap and not yet queued.</summary>
public class FallbackCandidateFilterTests
{
    private static readonly TimeSpan Cap = TimeSpan.FromMinutes(5);

    private static List<string> Survivors(
        IReadOnlyList<FallbackCandidate> candidates,
        TimeSpan? cap,
        params string[] queued
    )
    {
        return FallbackCandidateFilter
            .Apply(candidates, cap, new HashSet<string>(queued))
            .Select(c => c.Id)
            .ToList();
    }

    [Fact]
    public void Candidate_over_the_cap_is_dropped()
    {
        List<FallbackCandidate> input =
        [
            new("a", TimeSpan.FromMinutes(3)),
            new("b", TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1)),
        ];

        Survivors(input, Cap).Should().Equal("a");
    }

    [Fact]
    public void Candidate_exactly_at_the_cap_is_kept()
    {
        List<FallbackCandidate> input = [new("a", Cap), new("b", TimeSpan.FromMinutes(1))];

        Survivors(input, Cap).Should().Equal("a", "b");
    }

    [Fact]
    public void Candidate_with_unknown_length_is_kept()
    {
        List<FallbackCandidate> input = [new("a", null), new("b", TimeSpan.FromHours(1))];

        Survivors(input, Cap).Should().Equal("a");
    }

    [Fact]
    public void Candidate_already_queued_is_dropped_and_order_is_kept()
    {
        List<FallbackCandidate> input =
        [
            new("c", TimeSpan.FromMinutes(1)),
            new("a", TimeSpan.FromMinutes(1)),
            new("b", TimeSpan.FromMinutes(1)),
        ];

        Survivors(input, Cap, "a").Should().Equal("c", "b");
    }

    [Fact]
    public void Null_cap_keeps_every_length()
    {
        List<FallbackCandidate> input = [new("a", TimeSpan.FromHours(3)), new("b", null)];

        Survivors(input, null).Should().Equal("a", "b");
    }
}
