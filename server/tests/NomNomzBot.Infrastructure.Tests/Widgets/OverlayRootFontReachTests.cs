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
using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Stoney, 2026-12-10: "widgets should not scale, they should actually resize based on the actual css rules". The
/// root font size follows the OBS canvas height, so every rem grows at 1440p. These tests hold that every
/// first-party page takes that root size, that nothing grows twice, and that Now Playing text stays readable.
/// </summary>
public sealed partial class OverlayRootFontReachTests
{
    private const string AssetPrefix = "NomNomzBot.Infrastructure.Content.Widgets.Assets.";

    [Fact]
    public void The_canvas_root_font_rule_reaches_pages_without_the_widget_type()
    {
        RootRuleSelector()
            .Match(ThemeCss())
            .Success.Should()
            .BeTrue(
                "pages with no .nnz-widget root (audio, music player) mark their parts with .nnz-page"
            );
    }

    [Fact]
    public void Every_first_party_page_carries_a_part_the_root_font_rule_reaches()
    {
        List<string> pages = [.. Pages().Select(p => p.Name)];
        List<string> unreached =
        [
            .. Pages()
                .Where(p => !p.Source.Contains("nnz-widget") && !p.Source.Contains("nnz-page"))
                .Select(p => p.Name),
        ];

        pages.Should().HaveCount(25);
        unreached.Should().BeEmpty("every first-party page must grow its text with the canvas");
    }

    // The play field is fitted to the screen with one scale(). Its rem parts (pill borders, shadows, the score chip)
    // must reach the screen at 1080p size × H/1080 once, so the page root stays 16 stage pixels times Size.
    [Theory]
    [InlineData(1080, 1, 16)]
    [InlineData(1440, 1, 21.333)]
    [InlineData(2160, 1, 32)]
    [InlineData(1440, 1.5, 32)]
    public void The_drop_game_rem_parts_grow_once_with_the_canvas(
        int canvasHeight,
        double size,
        double expectedScreenPx
    )
    {
        Match rule = DropRootRule().Match(Asset("drop_game.vue"));
        rule.Success.Should().BeTrue("the drop game sets its own root font size");

        double rootPx = double.Parse(rule.Groups["px"].Value, CultureInfo.InvariantCulture) * size;
        double fieldFit = canvasHeight / 1080.0;

        (rootPx * fieldFit).Should().BeApproximately(expectedScreenPx, 0.001);
    }

    [Fact]
    public void Now_playing_text_is_at_least_18_pixels_at_1080p()
    {
        string css = StyleOf(Asset("now_playing.vue"));
        List<string> small =
        [
            .. CssRule()
                .Matches(css)
                .Where(r => !r.Groups["sel"].Value.Contains(".heart"))
                .SelectMany(r =>
                    FontSizeRem()
                        .Matches(r.Groups["body"].Value)
                        .Where(f =>
                            double.Parse(f.Groups["rem"].Value, CultureInfo.InvariantCulture) * 16
                            < 18
                        )
                        .Select(f => $"{r.Groups["sel"].Value.Trim()}: {f.Value}")
                ),
        ];

        small.Should().BeEmpty("the smallest Now Playing text is 18 px on a 1080p canvas");
    }

    private static string StyleOf(string page) =>
        page[page.IndexOf("<style", StringComparison.Ordinal)..];

    private static string ThemeCss()
    {
        using System.IO.Stream stream =
            typeof(FirstPartyWidgetCatalogue).Assembly.GetManifestResourceStream(
                "NomNomzBot.Infrastructure.Widgets.Theme.overlay-theme.css"
            )!;
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private static string Asset(string file)
    {
        using System.IO.Stream stream = typeof(FirstPartyWidgetCatalogue)
            .GetTypeInfo()
            .Assembly.GetManifestResourceStream(AssetPrefix + file)!;
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private static IEnumerable<(string Name, string Source)> Pages() =>
        typeof(FirstPartyWidgetCatalogue)
            .Assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(AssetPrefix, StringComparison.Ordinal) && n.EndsWith(".vue"))
            .Select(n => (n[AssetPrefix.Length..], Asset(n[AssetPrefix.Length..])));

    [GeneratedRegex(
        @"html:has\(\.nnz-widget,\s*\.nnz-page\)\s*\{\s*font-size:\s*calc\(16 \* var\(--nnz-px\) \* var\(--nnz-size, 1\)\);",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex RootRuleSelector();

    [GeneratedRegex(
        @"html:has\(\.nnz-widget\.nnz-drop\)\s*\{\s*font-size:\s*calc\((?<px>[\d.]+)px \* var\(--nnz-size, 1\)\);",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex DropRootRule();

    [GeneratedRegex(
        @"(?<sel>[^{}]+)\{(?<body>[^{}]*)\}",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex CssRule();

    [GeneratedRegex(
        @"font-size:\s*(?<rem>[\d.]+)rem",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex FontSizeRem();
}
