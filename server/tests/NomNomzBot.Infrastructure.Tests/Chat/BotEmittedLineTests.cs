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

using System.Globalization;
using FluentAssertions;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Tests.Chat;

/// <summary>
/// Proves the loop-guard marker itself (S009b) is safe to prepend to a real outbound line: it is a
/// Unicode FORMAT character (category <c>Cf</c>), the same class as zero-width joiners/separators that
/// every conformant text renderer (browsers, native chat clients) draws as zero width — so a viewer never
/// sees stray glyphs in a bot-emitted chat line, and stripping it back off recovers the exact text a
/// human typed. This does NOT prove any one platform's API (Twitch Helix, Kick, YouTube Live Chat)
/// preserves the codepoint byte-for-byte on its own round trip — that is asserted per platform by the
/// send→ingest round-trip tests beside each <c>IChatPlatform</c> implementation's tests.
/// </summary>
public sealed class BotEmittedLineTests
{
    [Fact]
    public void Stamp_prepends_the_marker_and_leaves_the_visible_text_untouched()
    {
        const string humanText = "gg well played, that raid was huge!";

        string stamped = BotEmittedLine.Stamp(humanText);

        stamped.Should().Be(BotEmittedLine.Marker + humanText);
        stamped
            .Substring(BotEmittedLine.Marker.Length)
            .Should()
            .Be(humanText, "the marker must not alter or truncate the text a viewer reads");
    }

    [Fact]
    public void The_marker_is_a_unicode_format_character_that_renders_as_zero_width()
    {
        BotEmittedLine.Marker.Should().HaveLength(1, "a single codepoint, not a visible sequence");
        CharUnicodeInfo
            .GetUnicodeCategory(BotEmittedLine.Marker[0])
            .Should()
            .Be(
                UnicodeCategory.Format,
                "a Format-category codepoint (like U+2063 INVISIBLE SEPARATOR) is defined to occupy no "
                    + "rendered width in any conformant text engine — the same class Twitch/Kick/YouTube's "
                    + "own chat clients already rely on for other zero-width formatting codepoints"
            );
    }

    [Fact]
    public void IsMarked_recognizes_the_marker_wherever_it_sits_in_the_line()
    {
        BotEmittedLine.IsMarked(BotEmittedLine.Marker + "leading").Should().BeTrue();
        BotEmittedLine.IsMarked("no marker here").Should().BeFalse();
    }

    [Fact]
    public void Clean_gives_back_the_text_without_the_marks_the_send_path_added()
    {
        string sent = BotEmittedLine.Stamp("https://twitch.tv/x") + BotEmittedLine.VariationMarker;

        BotEmittedLine.Clean(sent).Should().Be("https://twitch.tv/x");
    }

    [Fact]
    public void Clean_drops_a_fragment_that_held_only_a_mark_and_keeps_the_emotes()
    {
        IReadOnlyList<ChatMessageFragment> clean = BotEmittedLine.Clean([
            new() { Type = "text", Text = BotEmittedLine.Marker },
            new()
            {
                Type = "emote",
                Text = "stoney90Raid",
                EmoteId = "e-1",
            },
            new() { Type = "text", Text = " go" + BotEmittedLine.VariationMarker },
        ]);

        clean.Select(fragment => fragment.Text).Should().Equal("stoney90Raid", " go");
        clean[0].EmoteId.Should().Be("e-1");
    }
}
