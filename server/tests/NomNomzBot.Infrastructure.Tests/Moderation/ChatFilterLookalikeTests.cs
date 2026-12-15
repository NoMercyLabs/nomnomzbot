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

using System.Text.RegularExpressions;
using FluentAssertions;
using NomNomzBot.Infrastructure.Moderation;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Proves the Regex and Blocklist chat filters read the lookalike-folded form of a message
/// (<c>MessageNormalizer.ReadableForm</c>) before matching, so fullwidth and zero-width disguises still match.
/// </summary>
public sealed class ChatFilterLookalikeTests
{
    private const string FullwidthBadWord = "ｂａｄｗｏｒｄ";
    private const string ZeroWidthBadWord = "b​a​d​w​o​r​d";

    [Fact]
    public void Blocklist_matches_a_fullwidth_blocked_word()
    {
        bool match = ChatFilterService.BlocklistMatchesMessage(
            ["badword"],
            StringComparison.OrdinalIgnoreCase,
            $"you {FullwidthBadWord} you"
        );

        match.Should().BeTrue();
    }

    [Fact]
    public void Blocklist_matches_a_zero_width_split_word()
    {
        bool match = ChatFilterService.BlocklistMatchesMessage(
            ["badword"],
            StringComparison.OrdinalIgnoreCase,
            ZeroWidthBadWord
        );

        match.Should().BeTrue();
    }

    [Fact]
    public void Blocklist_ignores_a_clean_message()
    {
        bool match = ChatFilterService.BlocklistMatchesMessage(
            ["badword"],
            StringComparison.OrdinalIgnoreCase,
            "hello there"
        );

        match.Should().BeFalse();
    }

    [Fact]
    public void Regex_matches_a_fullwidth_blocked_word()
    {
        bool match = ChatFilterService.RegexMatchesMessage(
            "bad\\w+",
            RegexOptions.IgnoreCase,
            $"you {FullwidthBadWord} you"
        );

        match.Should().BeTrue();
    }
}
