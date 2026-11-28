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
/// Pins the drop generator (drop-game.md section 2): splitmix64 seeds xoshiro256**, and the first two draws
/// give the spawn and the landing offset. The expected numbers come from a separate reference
/// implementation, so a change to the generator or to the way a draw becomes a position fails here.
/// </summary>
public sealed class DropFlightTests
{
    [Theory]
    [InlineData(0UL, 11091344671253066420UL, 13793997310169335082UL, 1900383378846508768UL)]
    [InlineData(1UL, 12966619160104079557UL, 9600361134598540522UL, 10590380919521690900UL)]
    public void The_generator_stream_matches_the_reference_vector(
        ulong seed,
        ulong first,
        ulong second,
        ulong third
    )
    {
        Xoshiro256StarStar generator = new(seed);

        generator.Next().Should().Be(first);
        generator.Next().Should().Be(second);
        generator.Next().Should().Be(third);
    }

    [Theory]
    [InlineData(0UL, 50.0, 20.0, 78.6)]
    [InlineData(2UL, 50.0, 67.9, 47.3)]
    [InlineData(3UL, 50.0, 64.8, 3.1)]
    [InlineData(5UL, 50.0, 7.0, 39.2)]
    [InlineData(ulong.MaxValue, 50.0, 4.0, 47.0)]
    [InlineData(0UL, 10.0, 12.7, 38.6)]
    [InlineData(2UL, 10.0, 37.3, 7.3)]
    [InlineData(3UL, 10.0, 64.8, 36.9)]
    [InlineData(5UL, 10.0, 45.5, 0.8)]
    [InlineData(ulong.MaxValue, 10.0, 59.7, 7.0)]
    public void A_seed_gives_the_pinned_spawn_and_landing(
        ulong seed,
        double target,
        double spawnX,
        double landingX
    )
    {
        DropFlightPath path = DropFlight.Compute(seed, target, 50.0, 0.0);

        path.SpawnX.Should().Be(spawnX);
        path.LandingX.Should().Be(landingX, "a landing past the track end is reflected");
    }

    [Fact]
    public void The_same_seed_always_gives_the_same_path_and_another_seed_a_different_one()
    {
        DropFlightPath first = DropFlight.Compute(123456789UL, 40.0, 50.0, 0.0);
        DropFlightPath again = DropFlight.Compute(123456789UL, 40.0, 50.0, 0.0);
        DropFlightPath other = DropFlight.Compute(123456790UL, 40.0, 50.0, 0.0);

        again.Should().Be(first);
        other.Should().NotBe(first);
    }

    [Fact]
    public void A_boost_pulls_the_landing_toward_the_target_and_leaves_the_spawn_alone()
    {
        // Seed 0 sits 28.64 right of target 50; a boost of 0.5 halves that distance: 50 + 14.32 = 64.3.
        DropFlightPath plain = DropFlight.Compute(0UL, 50.0, 50.0, 0.0);
        DropFlightPath boosted = DropFlight.Compute(0UL, 50.0, 50.0, 0.5);

        boosted.LandingX.Should().Be(64.3);
        boosted.SpawnX.Should().Be(plain.SpawnX, "the seed and its stream do not change");
    }

    [Theory]
    [InlineData(50.0)]
    [InlineData(5.0)]
    [InlineData(95.0)]
    public void Sideways_travel_is_never_below_the_minimum(double target)
    {
        for (ulong seed = 0; seed < 20000; seed++)
        {
            DropFlightPath path = DropFlight.Compute(seed * 7919UL + 1UL, target, 50.0, 0.0);
            Math.Abs(path.LandingX - path.SpawnX)
                .Should()
                .BeGreaterThanOrEqualTo(
                    DropFlight.MinTravel - 0.001,
                    $"seed {seed} fell straight down"
                );
        }
    }

    [Theory]
    [InlineData(50.0)]
    [InlineData(5.0)]
    [InlineData(95.0)]
    public void Landings_do_not_pile_up_at_the_track_edges(double target)
    {
        int atEdge = 0;
        const int Count = 20000;
        for (ulong seed = 0; seed < Count; seed++)
        {
            DropFlightPath path = DropFlight.Compute(seed * 7919UL + 1UL, target, 50.0, 0.0);
            if (path.LandingX <= 0.0 || path.LandingX >= 100.0)
                atEdge++;
        }

        atEdge.Should().BeLessThan(Count / 50, "an edge is reflected, not clamped");
    }

    [Theory]
    [InlineData(50.0)]
    [InlineData(5.0)]
    [InlineData(95.0)]
    public void No_single_travel_distance_holds_more_than_a_few_percent_of_drops(double target)
    {
        const int Count = 20000;
        Dictionary<int, int> byTravel = [];
        int far = 0;
        for (ulong seed = 0; seed < Count; seed++)
        {
            DropFlightPath path = DropFlight.Compute(seed * 7919UL + 1UL, target, 50.0, 0.0);
            double travel = Math.Abs(path.LandingX - path.SpawnX);
            int key = (int)Math.Round(travel);
            byTravel[key] = byTravel.GetValueOrDefault(key) + 1;
            if (travel > 40.0)
                far++;
        }

        byTravel
            .Values.Max()
            .Should()
            .BeLessThan(Count * 3 / 100, "no spike at the minimum travel");
        far.Should().BeGreaterThan(Count / 5, "travel spans the track");
    }

    [Fact]
    public void Spawns_and_landings_cover_the_whole_track()
    {
        const int Count = 20000;
        double[] spawns = new double[Count];
        double[] landings = new double[Count];
        for (int i = 0; i < Count; i++)
        {
            DropFlightPath path = DropFlight.Compute((ulong)i * 7919UL + 1UL, 50.0, 50.0, 0.0);
            spawns[i] = path.SpawnX;
            landings[i] = path.LandingX;
        }

        StdDev(spawns).Should().BeGreaterThan(25.0);
        StdDev(landings).Should().BeGreaterThan(25.0);
    }

    private static double StdDev(double[] values)
    {
        double mean = values.Average();
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / values.Length);
    }

    [Fact]
    public void Seed_5266_at_target_95_keeps_its_spawn_on_the_track()
    {
        DropFlightPath path = DropFlight.Compute(5266UL, 95.0, 50.0, 0.0);

        path.SpawnX.Should()
            .BeInRange(0.0, 100.0, "a redrawn spawn past the track end starts the drop off stage");
        Math.Abs(path.LandingX - path.SpawnX)
            .Should()
            .BeGreaterThanOrEqualTo(DropFlight.MinTravel - 0.001);
    }

    [Theory]
    [InlineData(5.0)]
    [InlineData(50.0)]
    [InlineData(95.0)]
    public void Every_spawn_and_landing_stays_on_the_track(double target)
    {
        const int Count = 200000;
        int outside = 0;
        int tooShort = 0;
        for (ulong seed = 0; seed < Count; seed++)
        {
            DropFlightPath path = DropFlight.Compute(seed, target, 50.0, 0.0);
            if (
                path.SpawnX < 0.0
                || path.SpawnX > 100.0
                || path.LandingX < 0.0
                || path.LandingX > 100.0
            )
                outside++;
            if (Math.Abs(path.LandingX - path.SpawnX) < DropFlight.MinTravel - 0.001)
                tooShort++;
        }

        outside.Should().Be(0, "a spawn or a landing past the track end is off the stage");
        tooShort.Should().Be(0, "every drop travels at least MinTravel sideways");
    }
}
