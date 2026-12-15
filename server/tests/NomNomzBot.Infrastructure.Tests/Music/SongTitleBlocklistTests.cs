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
/// Proves <see cref="SongTitleBlocklist"/> refuses whole words and bracket tags, never substrings,
/// and names the first listed entry that hit.
/// </summary>
public sealed class SongTitleBlocklistTests
{
    [Fact]
    public void FirstHit_WholeWord_ReturnsTheEntry()
    {
        string? hit = SongTitleBlocklist.FirstHit("Big Bad Remix", ["remix"]);

        hit.Should().Be("remix");
    }

    [Fact]
    public void FirstHit_WordInsideAnotherWord_IsNoHit()
    {
        string? hit = SongTitleBlocklist.FirstHit("Class Act", ["ass"]);

        hit.Should().BeNull();
    }

    [Fact]
    public void FirstHit_TagEntry_MatchesTheBracketedText()
    {
        SongTitleBlocklist.FirstHit("Song Name [Live]", ["[live]"]).Should().Be("[live]");
        SongTitleBlocklist
            .FirstHit("Song Name (8D Audio)", ["(8d audio)"])
            .Should()
            .Be("(8d audio)");
    }

    [Fact]
    public void FirstHit_TagEntry_DoesNotMatchTheBareWordWithoutBrackets()
    {
        string? hit = SongTitleBlocklist.FirstHit("Live and Let Die", ["[live]"]);

        hit.Should().BeNull();
    }

    [Fact]
    public void FirstHit_IgnoresCase()
    {
        string? hit = SongTitleBlocklist.FirstHit("NIGHTCORE mix", ["Nightcore"]);

        hit.Should().Be("Nightcore");
    }

    [Fact]
    public void FirstHit_BlankEntries_AreIgnored()
    {
        string? hit = SongTitleBlocklist.FirstHit("Any Title", ["", "   ", "\t"]);

        hit.Should().BeNull();
    }

    [Fact]
    public void FirstHit_MultipleHits_ReturnsTheFirstListedEntry()
    {
        string? hit = SongTitleBlocklist.FirstHit(
            "Remix [Live] cover",
            ["cover", "[live]", "remix"]
        );

        hit.Should().Be("cover");
    }

    [Fact]
    public void FirstHit_LaterOccurrenceIsWholeWord_StillHits()
    {
        string? hit = SongTitleBlocklist.FirstHit("Classy ass song", ["ass"]);

        hit.Should().Be("ass");
    }
}
