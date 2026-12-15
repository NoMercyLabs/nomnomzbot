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
/// Proves <see cref="FallbackSongPicker"/>: a pass visits every id once, no id repeats within the last N picks
/// (also across the reshuffle), a shrinking pool never yields a removed id, and an empty pool yields null.
/// </summary>
public class FallbackSongPickerTests
{
    private static readonly string[] Pool = { "a", "b", "c", "d", "e", "f" };

    [Fact]
    public void Full_pass_hits_every_id_exactly_once()
    {
        FallbackSongPicker picker = new(2, new Random(1));

        List<string?> picks = Enumerable
            .Range(0, Pool.Length)
            .Select(_ => picker.Next(Pool))
            .ToList();

        picks.Should().BeEquivalentTo(Pool);
        picks.Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    public void No_id_repeats_within_last_N_across_pass_boundaries(int seed)
    {
        const int avoid = 3;
        FallbackSongPicker picker = new(avoid, new Random(seed));

        List<string?> picks = Enumerable.Range(0, 60).Select(_ => picker.Next(Pool)).ToList();

        for (int i = 0; i < picks.Count; i++)
        {
            IEnumerable<string?> window = picks
                .Skip(Math.Max(0, i - avoid))
                .Take(Math.Min(avoid, i));
            window.Should().NotContain(picks[i], $"pick {i} repeated inside the last {avoid}");
        }
    }

    [Fact]
    public void Pool_smaller_than_N_plus_one_still_returns_and_avoids_immediate_repeat()
    {
        string[] small = { "x", "y" };
        FallbackSongPicker picker = new(5, new Random(3));

        List<string?> picks = Enumerable.Range(0, 10).Select(_ => picker.Next(small)).ToList();

        picks.Should().OnlyContain(p => p != null);
        for (int i = 1; i < picks.Count; i++)
            picks[i].Should().NotBe(picks[i - 1]);
    }

    [Fact]
    public void Pool_shrink_never_returns_a_removed_id()
    {
        FallbackSongPicker picker = new(1, new Random(5));
        picker.Next(Pool);
        picker.Next(Pool);
        string[] shrunk = { "a", "b", "c" };

        List<string?> picks = Enumerable.Range(0, 12).Select(_ => picker.Next(shrunk)).ToList();

        picks.Should().OnlyContain(p => shrunk.Contains(p));
    }

    [Fact]
    public void Pool_growth_new_id_is_picked_within_one_pass()
    {
        FallbackSongPicker picker = new(1, new Random(9));
        string[] start = { "a", "b", "c" };
        picker.Next(start);
        string[] grown = { "a", "b", "c", "z" };

        List<string?> picks = Enumerable.Range(0, 4).Select(_ => picker.Next(grown)).ToList();

        picks.Should().Contain("z");
    }

    [Fact]
    public void Empty_pool_returns_null()
    {
        FallbackSongPicker picker = new(2, new Random(1));

        picker.Next(Array.Empty<string>()).Should().BeNull();
    }
}
