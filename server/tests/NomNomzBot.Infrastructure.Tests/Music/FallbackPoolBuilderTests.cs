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
/// Proves the fallback pool holds each video id once, in first-seen order, with blank ids dropped.
/// </summary>
public class FallbackPoolBuilderTests
{
    [Fact]
    public void Build_OverlapAcrossTwoPlaylists_KeepsEachIdOnce()
    {
        IReadOnlyList<string> pool = FallbackPoolBuilder.Build([
            ["a", "b", "c"],
            ["c", "d", "a"],
        ]);

        pool.Should().Equal("a", "b", "c", "d");
    }

    [Fact]
    public void Build_BlankIds_AreDropped()
    {
        IReadOnlyList<string> pool = FallbackPoolBuilder.Build([
            ["a", "", "  "],
            [null!, "b"],
        ]);

        pool.Should().Equal("a", "b");
    }

    [Fact]
    public void Build_EmptyInput_ReturnsEmptyPool()
    {
        FallbackPoolBuilder.Build([]).Should().BeEmpty();
        FallbackPoolBuilder
            .Build([
                [],
                [],
            ])
            .Should()
            .BeEmpty();
    }

    [Fact]
    public void Build_PreservesFirstSeenOrder_AndIsCaseSensitive()
    {
        IReadOnlyList<string> pool = FallbackPoolBuilder.Build([
            ["z", "y"],
            ["x", "z"],
            ["Y", "y"],
        ]);

        pool.Should().Equal("z", "y", "x", "Y");
    }
}
