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
using NomNomzBot.Infrastructure.Games.Catalog;

namespace NomNomzBot.Infrastructure.Tests.Games;

/// <summary>
/// Pins the deterministic bump rules (drop-game.md section 11). The golden vectors are worked out by hand from
/// the contract in <see cref="DropBumpSimulation"/>, so a TypeScript port must reproduce them exactly.
/// Order matters: a drop is bumped by the drops that arrived BEFORE it, so the same drops in another order can
/// rest elsewhere (the order test documents this).
/// </summary>
public sealed class DropBumpSimulationTests
{
    private static DropBumpInput Drop(ulong seed, int landing, int spawn = 100) =>
        new(seed, spawn, landing);

    [Fact]
    public void The_round_seed_is_the_two_halves_of_the_session_id_xored()
    {
        DropBumpSimulation
            .RoundSeed(Guid.Parse("00000000-0000-0000-0000-000000000001"))
            .Should()
            .Be(1UL);
        DropBumpSimulation
            .RoundSeed(Guid.Parse("0192a000-0000-7000-8000-0000000000e1"))
            .Should()
            .Be(0x8192A000000070E1UL);
    }

    [Fact]
    public void Golden_vector_three_drops_on_the_same_spot_are_pushed_apart()
    {
        // Round seed 0: the tie pushes left (bit 0 of seed xor round seed is 0). Drop 3 lands 30 from the first
        // one and is pushed right, away from it, to 500 + 60.
        IReadOnlyList<DropBumpResult> result = DropBumpSimulation.Resolve(
            0UL,
            [Drop(0, 500), Drop(0, 500), Drop(0, 530)]
        );

        result.Select(r => r.FinalTenths).Should().Equal(500, 440, 560);
        result.Select(r => r.Bumped).Should().Equal(false, true, true);
    }

    [Fact]
    public void An_exact_tie_goes_right_when_bit_zero_of_seed_xor_round_seed_is_one()
    {
        IReadOnlyList<DropBumpResult> result = DropBumpSimulation.Resolve(
            1UL,
            [Drop(0, 500), Drop(0, 500)]
        );

        result[1].FinalTenths.Should().Be(560);
    }

    [Fact]
    public void A_bump_next_to_an_edge_reflects_instead_of_leaving_the_track()
    {
        // Resting at 20, a drop landing at 20 is pushed left to -40, which reflects to 40... but 40 is within
        // 60 of 20, so it is bumped again (right, away from 20): 80. Edge reflection is integer and exact.
        IReadOnlyList<DropBumpResult> result = DropBumpSimulation.Resolve(
            0UL,
            [Drop(0, 20), Drop(0, 20)]
        );

        result[1].FinalTenths.Should().Be(80);
    }

    [Fact]
    public void A_bumped_drop_travels_to_its_seeded_landing_first_and_deflects_from_there()
    {
        IReadOnlyList<DropBumpResult> result = DropBumpSimulation.Resolve(
            0UL,
            [Drop(0, 500), Drop(0, 500, spawn: 900)]
        );

        result[0].Path.Should().Equal(new DropWaypoint(0, 100), new DropWaypoint(3000, 500));
        result[1]
            .Path.Should()
            .Equal(
                new DropWaypoint(0, 900),
                new DropWaypoint(2250, 500),
                new DropWaypoint(3000, 440)
            );
    }

    [Fact]
    public void The_same_round_seed_and_drops_always_give_the_same_result()
    {
        List<DropBumpInput> drops = [.. RandomDrops(40, 7)];

        DropBumpSimulation
            .Resolve(99UL, drops)
            .Select(r => r.FinalTenths)
            .Should()
            .Equal(DropBumpSimulation.Resolve(99UL, drops).Select(r => r.FinalTenths));
    }

    [Fact]
    public void Arrival_order_matters_and_the_first_drop_is_never_moved()
    {
        DropBumpInput a = Drop(0, 500);
        DropBumpInput b = Drop(0, 530);

        IReadOnlyList<DropBumpResult> ab = DropBumpSimulation.Resolve(0UL, [a, b]);
        IReadOnlyList<DropBumpResult> ba = DropBumpSimulation.Resolve(0UL, [b, a]);

        ab[0].FinalTenths.Should().Be(500);
        ba[0].FinalTenths.Should().Be(530);
        ab[1].FinalTenths.Should().NotBe(ba[1].FinalTenths);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(0xFFFFFFFFFFFFFFFFUL)]
    public void Every_resting_position_stays_on_the_track_and_the_path_is_well_formed(
        ulong roundSeed
    )
    {
        IReadOnlyList<DropBumpResult> result = DropBumpSimulation.Resolve(
            roundSeed,
            [.. RandomDrops(200, (int)(roundSeed % 1000))]
        );

        result.Should().HaveCount(200);
        foreach (DropBumpResult r in result)
        {
            r.FinalTenths.Should().BeInRange(0, DropBumpSimulation.TrackTenths);
            r.Path.Should().HaveCountGreaterThanOrEqualTo(2);
            r.Path.Select(p => p.TimeMs).Should().BeInAscendingOrder();
            r.Path.Last().XTenths.Should().Be(r.FinalTenths);
            r.Path.Last().TimeMs.Should().Be(3000);
        }
    }

    [Fact]
    public void Drops_the_round_has_room_for_never_rest_closer_than_one_drop_size()
    {
        // 8 drops on a 1000 wide track: with room to spare, the settled positions keep their distance.
        IReadOnlyList<DropBumpResult> result = DropBumpSimulation.Resolve(
            5UL,
            [.. RandomDrops(8, 3)]
        );

        List<int> xs = [.. result.Select(r => r.FinalTenths)];
        for (int i = 0; i < xs.Count; i++)
        for (int j = 0; j < i; j++)
            Math.Abs(xs[i] - xs[j])
                .Should()
                .BeGreaterThanOrEqualTo(
                    DropBumpSimulation.SizeTenths,
                    $"drops {j} and {i} must not overlap"
                );
    }

    [Fact]
    public void A_landing_outside_the_track_is_clamped_before_the_simulation_uses_it()
    {
        DropBumpSimulation
            .Resolve(0UL, [Drop(0, -50), Drop(0, 5000)])
            .Select(r => r.FinalTenths)
            .Should()
            .AllSatisfy(x => x.Should().BeInRange(0, 1000));
    }

    private static IEnumerable<DropBumpInput> RandomDrops(int count, int salt)
    {
        Random random = new(salt);
        for (int i = 0; i < count; i++)
        {
            ulong seed = (ulong)random.NextInt64();
            DropFlightPath path = DropFlight.Compute(seed, random.Next(0, 1000) / 10.0, 50.0, 0.0);
            yield return new(
                seed,
                (int)Math.Round(path.SpawnX * 10),
                (int)Math.Round(path.LandingX * 10)
            );
        }
    }
}
