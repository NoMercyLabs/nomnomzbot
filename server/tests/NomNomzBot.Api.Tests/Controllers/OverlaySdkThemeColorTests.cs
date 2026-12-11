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

using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using Jint;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Controllers;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The overlay theme color setting changes the one main color variable of the look it is on, and the layout
/// settings reach the two layout variables. The script under test is the real one the overlay SDK serves, run
/// against a recording stand-in for the page root.
/// </summary>
public sealed partial class OverlaySdkThemeColorTests
{
    private const string StartMarker = "var THEMES = ";
    private const string EndMarker = "applyTheme(currentSettings);";

    private static string ServedSdk()
    {
        OverlaySdkController controller = new()
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
        return controller.Get().Should().BeOfType<ContentResult>().Subject.Content ?? string.Empty;
    }

    /// <summary>The theme block of the SDK (tables and functions) run against a root that records its style.</summary>
    private static Engine ThemeEngine()
    {
        string sdk = ServedSdk();
        int start = sdk.IndexOf(StartMarker, StringComparison.Ordinal);
        int end = sdk.IndexOf(EndMarker, start, StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, "the SDK holds the theme block");
        end.Should().BeGreaterThan(start);

        Engine engine = new();
        engine.Execute(
            """
            var styles = {};
            var attrs = {};
            var params = { get: function () { return null; } };
            var document = { documentElement: {
              setAttribute: function (k, v) { attrs[k] = v; },
              style: {
                setProperty: function (k, v) { styles[k] = v; },
                removeProperty: function (k) { delete styles[k]; }
              }
            } };
            """
        );
        engine.Execute(sdk[start..end]);
        return engine;
    }

    private static Dictionary<string, string> Applied(Engine engine, string settingsJson)
    {
        engine.Execute("styles = {}; applyTheme(" + settingsJson + ");");
        return engine
            .Evaluate("Object.keys(styles).map(function (k) { return k + '=' + styles[k]; })")
            .AsArray()
            .Select(v => v.AsString().Split('=', 2))
            .ToDictionary(p => p[0], p => p[1]);
    }

    [Theory]
    [InlineData("sticker", "--nnz-accent")]
    [InlineData("ink", "--nnz-accent")]
    [InlineData("print", "--nnz-surface")]
    [InlineData("classic", "--nnz-accent")]
    public void A_chosen_color_sets_the_main_variable_of_the_look_it_is_on_and_no_other(
        string theme,
        string mainVariable
    )
    {
        Engine engine = ThemeEngine();

        Dictionary<string, string> styles = Applied(
            engine,
            $"{{ overlayTheme: '{theme}', accentColor: '#123abc' }}"
        );

        styles[mainVariable].Should().Be("#123abc");
        styles.Where(kv => kv.Value == "#123abc").Select(kv => kv.Key).Should().Equal(mainVariable);
    }

    // The chat box once had its own theme setting (dark, light, transparent). A saved bag that still holds it and
    // has no overlayTheme keeps a matching look; a stale or unknown value falls back to the default, never throws.
    [Theory]
    [InlineData("{ theme: 'dark' }", "classic")]
    [InlineData("{ theme: 'light' }", "sticker")]
    [InlineData("{ theme: 'transparent' }", "ink")]
    [InlineData("{ theme: 'dark', overlayTheme: 'print' }", "print")]
    [InlineData("{ theme: 'transparent', overlayTheme: 'sticker' }", "ink")]
    [InlineData("{ theme: 'dark', overlayTheme: 'sticker' }", "classic")]
    [InlineData("{ theme: 'transparent', overlayTheme: 'classic' }", "classic")]
    [InlineData("{ theme: 'constructor', overlayTheme: 'sticker' }", "sticker")]
    [InlineData("{ theme: 'constructor' }", "sticker")]
    [InlineData("{ theme: 42 }", "sticker")]
    [InlineData("{}", "sticker")]
    public void An_old_chat_box_theme_value_maps_to_the_shared_theme_and_a_stale_one_is_harmless(
        string settings,
        string expected
    )
    {
        Engine engine = ThemeEngine();

        Applied(engine, settings);

        engine.Evaluate("attrs['data-nnz-theme']").AsString().Should().Be(expected);
    }

    // Owner report 2026-11-25: a dark chosen color on a print overlay kept dark text, so nothing read.
    [Theory]
    [InlineData("print", "#000000", "--nnz-text", "#ffffff")]
    [InlineData("print", "#ffff00", "--nnz-text", "#121212")]
    [InlineData("sticker", "#000000", "--nnz-on-accent", "#ffffff")]
    [InlineData("sticker", "#ffff00", "--nnz-on-accent", "#121212")]
    public void Text_on_a_chosen_color_is_black_or_white_for_contrast(
        string theme,
        string color,
        string textVariable,
        string ink
    )
    {
        Dictionary<string, string> styles = Applied(
            ThemeEngine(),
            $"{{ overlayTheme: '{theme}', accentColor: '{color}' }}"
        );

        styles[textVariable].Should().Be(ink);
    }

    // Audit 2026-11-27: on a print overlay in #fe0853 the muted labels of the raid recap read 3.28:1, under
    // WCAG AA. The muted type was a fixed 74% of the ink, whatever the chosen color. It now stays that soft
    // only while it still reads 4.5:1 on the color, and turns to the full ink when nothing softer does.
    [Theory]
    [InlineData("#fe0853")]
    [InlineData("#e6094d")]
    [InlineData("#ff0000")]
    [InlineData("#767676")]
    [InlineData("#808080")]
    [InlineData("#00a000")]
    [InlineData("#0000ff")]
    [InlineData("#000000")]
    [InlineData("#ffff00")]
    public void Muted_text_on_a_chosen_print_color_reads_at_least_4_5_to_1(string color)
    {
        Dictionary<string, string> styles = Applied(
            ThemeEngine(),
            $"{{ overlayTheme: 'print', accentColor: '{color}' }}"
        );

        double[] surface = Rgb(color);
        double[] muted = Composite(styles["--nnz-muted"], surface);

        Contrast(muted, surface).Should().BeGreaterThanOrEqualTo(4.5, styles["--nnz-muted"]);
    }

    [Fact]
    public void Muted_text_keeps_the_soft_look_on_a_color_where_it_already_reads()
    {
        Applied(ThemeEngine(), "{ overlayTheme: 'print', accentColor: '#ffff00' }")["--nnz-muted"]
            .Should()
            .Be("rgba(18, 18, 18, 0.74)");
    }

    // In print the chosen color is the surface and the accent is its ink. A widget that tints its surface with
    // the accent darkens the very color the ink was picked for, and its type drops under AA (the raid recap
    // read 4.03:1 with full black ink). Every such tint is set back to the plain surface in print.
    [Fact]
    public void No_first_party_widget_tints_the_print_surface_with_the_accent()
    {
        Assembly assets = typeof(FirstPartyWidgetCatalogue).Assembly;
        List<string> offenders = [];
        foreach (string name in assets.GetManifestResourceNames().Where(n => n.EndsWith(".vue")))
        {
            using Stream stream = assets.GetManifestResourceStream(name)!;
            using StreamReader reader = new(stream);
            string source = reader.ReadToEnd();
            foreach (
                Match block in Regex.Matches(
                    source,
                    @"^([^\s{}][^{}\n]*?)\s*\{[^}]*color-mix\(in srgb, var\(--nnz-surface\)[^)]*var\(--nnz-accent\)\)",
                    RegexOptions.Multiline
                )
            )
            {
                string selector = block.Groups[1].Value.Trim();
                if (
                    !source.Contains(
                        $"[data-nnz-theme='print'] {selector} {{ background: var(--nnz-surface); }}"
                    )
                )
                    offenders.Add($"{name}: {selector}");
            }
        }

        offenders.Should().BeEmpty("print keeps its chosen surface color pure under the ink");
    }

    private static double[] Rgb(string hex) =>
        [.. new[] { 1, 3, 5 }.Select(i => (double)Convert.ToInt32(hex.Substring(i, 2), 16))];

    /// <summary>An <c>rgba(r, g, b, a)</c> or <c>#rrggbb</c> color painted over an opaque background.</summary>
    private static double[] Composite(string color, double[] background)
    {
        if (color.StartsWith('#'))
            return Rgb(color);
        double[] parts =
        [
            .. color
                .Replace("rgba(", "")
                .Replace(")", "")
                .Split(',')
                .Select(p => double.Parse(p, System.Globalization.CultureInfo.InvariantCulture)),
        ];
        double alpha = parts[3];
        return [.. background.Select((b, i) => (parts[i] * alpha) + (b * (1 - alpha)))];
    }

    private static double Luminance(double[] rgb)
    {
        double[] linear =
        [
            .. rgb.Select(v =>
            {
                double c = v / 255;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }),
        ];
        return (0.2126 * linear[0]) + (0.7152 * linear[1]) + (0.0722 * linear[2]);
    }

    private static double Contrast(double[] a, double[] b)
    {
        double la = Luminance(a);
        double lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    [Theory]
    [InlineData("")]
    [InlineData("reset")]
    [InlineData("#9146ff")]
    public void An_empty_reset_or_legacy_color_leaves_the_look_its_own_color(string color)
    {
        Dictionary<string, string> styles = Applied(
            ThemeEngine(),
            $"{{ overlayTheme: 'print', accentColor: '{color}' }}"
        );

        styles.Keys.Should().NotContain(["--nnz-accent", "--nnz-surface"]);
    }

    [Theory]
    [InlineData("sticker", "--nnz-accent")]
    [InlineData("print", "--nnz-surface")]
    public void The_global_color_replaces_the_look_color_when_the_widget_has_no_color_of_its_own(
        string theme,
        string mainVariable
    )
    {
        Engine engine = ThemeEngine();

        // Empty, "reset", the look's own main color and a pre-themes default all mean "no color of its own".
        foreach (string own in new[] { "", "reset", "#9146ff", "#ff2d6f" })
            Applied(
                engine,
                $"{{ overlayTheme: '{theme}', accentColor: '{own}', globalAccentColor: '#0a1b2c' }}"
            )[mainVariable]
                .Should()
                .Be("#0a1b2c", $"own color '{own}'");
    }

    [Fact]
    public void The_widgets_own_color_beats_the_global_color()
    {
        Dictionary<string, string> styles = Applied(
            ThemeEngine(),
            "{ overlayTheme: 'sticker', accentColor: '#123abc', globalAccentColor: '#0a1b2c' }"
        );

        styles["--nnz-accent"].Should().Be("#123abc");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-color")]
    [InlineData("red")]
    public void An_empty_or_invalid_global_color_leaves_the_look_its_own_color(string global)
    {
        Dictionary<string, string> styles = Applied(
            ThemeEngine(),
            $"{{ overlayTheme: 'sticker', accentColor: '', globalAccentColor: '{global}' }}"
        );

        styles.Keys.Should().NotContain(["--nnz-accent", "--nnz-surface"]);
    }

    [Fact]
    public void The_main_color_of_every_look_counts_as_untouched_so_the_default_does_not_override_it()
    {
        Engine engine = ThemeEngine();

        foreach ((string theme, string main) in FirstPartyWidgetCatalogue.ThemeMainColors)
            Applied(engine, $"{{ overlayTheme: '{theme}', accentColor: '{main}' }}")
                .Keys.Should()
                .NotContain(["--nnz-accent", "--nnz-surface"], theme);
    }

    [Fact]
    public void The_script_tables_equal_the_catalogue_tables_and_the_setting_default_is_the_default_look_main_color()
    {
        Engine engine = ThemeEngine();

        foreach ((string theme, string main) in FirstPartyWidgetCatalogue.ThemeMainColors)
            engine.Evaluate($"MAIN_COLOR['{theme}']").AsString().Should().Be(main, theme);
        engine
            .Evaluate("THEMES.join(',')")
            .AsString()
            .Should()
            .Be(string.Join(',', FirstPartyWidgetCatalogue.Themes));

        List<WidgetSettingsField> colors =
        [
            .. new WidgetSettingsSchemaProvider()
                .GetAll()
                .Where(s => s.Fields.Any(f => f.Key == FirstPartyWidgetCatalogue.ThemeSettingKey))
                .SelectMany(s => s.Fields)
                .Where(f => f.Key == FirstPartyWidgetCatalogue.AccentSettingKey),
        ];
        colors.Should().NotBeEmpty("widgets offer the color setting");
        colors
            .Should()
            .OnlyContain(f =>
                (string?)f.Default
                == FirstPartyWidgetCatalogue.ThemeMainColors[FirstPartyWidgetCatalogue.Themes[0]]
            );
    }

    [Fact]
    public void The_edge_offset_and_size_settings_set_the_two_layout_variables_and_clamp_the_size()
    {
        Engine engine = ThemeEngine();

        Dictionary<string, string> styles = Applied(engine, "{ edgeOffset: 40, scale: 150 }");
        styles["--nnz-edge"].Should().Be("calc(40 * var(--nnz-px))");
        styles["--nnz-size"].Should().Be("1.5");

        Applied(engine, "{ scale: 900 }")["--nnz-size"].Should().Be("2");
        Applied(engine, "{ scale: 10 }")["--nnz-size"].Should().Be("0.5");
        Applied(engine, "{}").Keys.Should().NotContain(["--nnz-edge", "--nnz-size"]);
    }

    // Owner report 2026-11-26: one edge distance on every side doubles the gap between two widgets that
    // share a corner. Each side margin sets its own variable; an empty side keeps the edge distance.
    [Fact]
    public void Each_side_margin_sets_its_own_variable_and_an_empty_side_keeps_the_edge_distance()
    {
        Engine engine = ThemeEngine();

        Dictionary<string, string> styles = Applied(
            engine,
            "{ marginTop: 0, marginRight: 32, marginBottom: '', marginLeft: 5000 }"
        );

        styles["--nnz-m-top"].Should().Be("calc(0 * var(--nnz-px))");
        styles["--nnz-m-right"].Should().Be("calc(32 * var(--nnz-px))");
        styles["--nnz-m-left"].Should().Be("calc(2000 * var(--nnz-px))");
        styles.Keys.Should().NotContain("--nnz-m-bottom");
        Applied(engine, "{ marginTop: -4 }").Keys.Should().NotContain("--nnz-m-top");
    }

    // Stoney, 2026-12-10: "widgets should not scale, they should actually resize based on the actual css rules,
    // not some fucky ass yolo scaling applied on top". The page is never zoomed: the root font size follows the
    // OBS canvas height (canvasHeight in the address) and the Size (%) setting, and every length is rem.
    [Theory]
    [InlineData(null, null, 16)]
    [InlineData("1080", null, 16)]
    [InlineData("1440", null, 21.333)]
    [InlineData("1440", 150, 32)]
    [InlineData("1080", 50, 8)]
    public void The_root_font_size_follows_the_canvas_height_and_the_size_setting(
        string? canvasHeight,
        int? size,
        double expectedPx
    )
    {
        Engine engine = ThemeEngine();
        engine.Execute(
            "params = { get: function (k) { return k === 'canvasHeight' ? "
                + (canvasHeight is null ? "null" : $"'{canvasHeight}'")
                + " : null; } };"
        );

        Dictionary<string, string> styles = Applied(
            engine,
            size is null ? "{}" : $"{{ scale: {size} }}"
        );

        string canvas = styles.GetValueOrDefault("--nnz-canvas-h", "1080px");
        string factor = styles.GetValueOrDefault("--nnz-size", "1");
        string css = OverlayThemeCss();
        string pxRule = PxRule().Match(css).Groups["e"].Value;
        string fontRule = RootFontRule().Match(css).Groups["e"].Value;
        pxRule.Should().Be("var(--nnz-canvas-h, 1080px) / 1080");
        fontRule.Should().Be("16 * var(--nnz-px) * var(--nnz-size, 1)");

        string expression = fontRule
            .Replace("var(--nnz-px)", "(" + pxRule + ")")
            .Replace("var(--nnz-canvas-h, 1080px)", canvas.Replace("px", ""))
            .Replace("var(--nnz-size, 1)", factor);
        new Engine().Evaluate(expression).AsNumber().Should().BeApproximately(expectedPx, 0.001);
        styles.Keys.Should().NotContain("zoom");
    }

    [Fact]
    public void A_canvas_height_past_8K_is_capped_and_a_bad_one_falls_back_to_1080()
    {
        Engine engine = ThemeEngine();
        engine.Execute(
            "params = { get: function (k) { return k === 'canvasHeight' ? '99999' : null; } };"
        );
        Applied(engine, "{}")["--nnz-canvas-h"].Should().Be("8640px");

        engine.Execute(
            "params = { get: function (k) { return k === 'canvasHeight' ? 'abc' : null; } };"
        );
        Applied(engine, "{}").Keys.Should().NotContain("--nnz-canvas-h");
    }

    // Saved settings from the zoom era still carry designWidth, designHeight and pageFit. They keep working: the
    // page reads none of them, so nothing zooms and no viewport unit is rewritten.
    [Fact]
    public void Old_saved_size_settings_never_zoom_the_page()
    {
        Engine engine = ThemeEngine();
        engine.Execute("var window = { innerWidth: 1280, innerHeight: 720 };");

        Dictionary<string, string> styles = Applied(
            engine,
            "{ designWidth: 1920, designHeight: 1080, pageFit: false, scale: 120 }"
        );

        styles.Keys.Should().NotContain(["zoom", "--nnz-vw", "--nnz-vh", "--nnz-scale"]);
        styles["--nnz-size"].Should().Be("1.2");
    }

    private static string OverlayThemeCss()
    {
        using Stream stream = typeof(FirstPartyWidgetCatalogue).Assembly.GetManifestResourceStream(
            "NomNomzBot.Infrastructure.Widgets.Theme.overlay-theme.css"
        )!;
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(
        @"--nnz-px:\s*calc\((?<e>[^;]+)\);",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex PxRule();

    [GeneratedRegex(
        @"html:has\(\.nnz-widget,\s*\.nnz-page\)\s*\{\s*font-size:\s*calc\((?<e>[^;]+)\);",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex RootFontRule();

    // A CSS zoom property, or a script that sets one.
    [GeneratedRegex(
        @"(?<![\w-])zoom\s*:|\.style\.zoom\b|setProperty\(\s*[""']zoom[""']",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ZoomSite();

    [GeneratedRegex(@"--nnz-v[wh]\b", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ZoomedViewportUnit();

    private static IEnumerable<(string Name, string Source)> ShippedPages()
    {
        Assembly assets = typeof(FirstPartyWidgetCatalogue).Assembly;
        foreach (
            string name in assets
                .GetManifestResourceNames()
                .Where(n => n.EndsWith(".vue") || n.EndsWith("overlay-theme.css"))
        )
        {
            using Stream stream = assets.GetManifestResourceStream(name)!;
            using StreamReader reader = new(stream);
            yield return (name, reader.ReadToEnd());
        }
        yield return ("overlay-look.js", OverlayThemeController.LookScript);
    }

    private static List<string> ZoomSites(IEnumerable<(string Name, string Source)> pages) =>
        [
            .. pages.SelectMany(p =>
                ZoomSite().Matches(p.Source).Select(m => $"{p.Name}: {m.Value}")
            ),
        ];

    // The check itself is proven first: a planted zoom line is found.
    [Fact]
    public void The_zoom_check_finds_a_planted_zoom_line()
    {
        ZoomSites([("planted.vue", "<style>\n.card {\n  zoom: 1.45;\n}\n</style>")])
            .Should()
            .Equal("planted.vue: zoom:");
        ZoomSites([("planted.js", "root.style.setProperty('zoom', '2');")])
            .Should()
            .ContainSingle();
    }

    [Fact]
    public void No_first_party_widget_page_the_theme_or_the_look_script_sets_a_zoom()
    {
        List<(string Name, string Source)> pages = [.. ShippedPages()];
        pages.Count.Should().BeGreaterThan(20, "every first-party widget page is checked");

        ZoomSites(pages).Should().BeEmpty("sizes come from rem and real CSS, never from a zoom");
    }

    // With no page zoom, plain vw and vh are one percent of the browser source again; the zoomed stand-ins are gone.
    [Fact]
    public void No_first_party_widget_uses_the_old_zoomed_viewport_units()
    {
        List<string> offenders =
        [
            .. ShippedPages()
                .SelectMany(p =>
                    ZoomedViewportUnit().Matches(p.Source).Select(m => $"{p.Name}: {m.Value}")
                ),
        ];

        offenders.Should().BeEmpty("a widget writes plain vw and vh");
    }
}
