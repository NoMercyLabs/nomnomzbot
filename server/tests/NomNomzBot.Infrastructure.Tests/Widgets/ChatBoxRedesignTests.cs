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
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>WCAG 2.x contrast over the theme tokens of <c>overlay-theme.css</c>.</summary>
internal static class ThemeContrast
{
    private static readonly string Css = LoadResource("overlay-theme.css");

    public static string LoadResource(string suffix)
    {
        Assembly assembly = typeof(FirstPartyWidgetCatalogueSeeder).Assembly;
        string name = assembly
            .GetManifestResourceNames()
            .Single(n => n.EndsWith(suffix, StringComparison.Ordinal));
        using System.IO.Stream stream = assembly.GetManifestResourceStream(name)!;
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    /// <summary>The token map of a theme: the sticker base with the theme's own overrides on top.</summary>
    public static Dictionary<string, string> Tokens(string theme)
    {
        Dictionary<string, string> tokens = [];
        string[] chain = theme == "sticker" ? ["sticker"] : ["sticker", theme];
        foreach (string name in chain)
        {
            Match block = Regex.Match(Css, @"\[data-nnz-theme='" + name + @"'\]\s*\{([^}]*)\}");
            block.Success.Should().BeTrue($"theme '{name}' needs a token block");
            foreach (
                Match token in Regex.Matches(block.Groups[1].Value, @"--nnz-([a-z-]+):\s*([^;]+);")
            )
                tokens[token.Groups[1].Value] = token.Groups[2].Value.Trim();
        }
        return tokens;
    }

    public static string Resolve(Dictionary<string, string> tokens, string name)
    {
        string value = tokens[name];
        Match reference = Regex.Match(value, @"^var\(--nnz-([a-z-]+)\)$");
        return reference.Success ? Resolve(tokens, reference.Groups[1].Value) : value;
    }

    /// <summary>Red, green, blue (0-255) and alpha (0-1) of a #hex or rgba() colour.</summary>
    public static (double R, double G, double B, double A) Parse(string color)
    {
        color = color.Trim();
        if (color.StartsWith('#'))
        {
            string hex = color[1..];
            if (hex.Length == 3)
                hex = string.Concat(hex.Select(c => $"{c}{c}"));
            return (
                Convert.ToInt32(hex[..2], 16),
                Convert.ToInt32(hex[2..4], 16),
                Convert.ToInt32(hex[4..6], 16),
                1
            );
        }
        Match rgba = Regex.Match(
            color,
            @"^rgba?\(\s*([\d.]+)\s*,\s*([\d.]+)\s*,\s*([\d.]+)\s*(?:,\s*([\d.]+)\s*)?\)$"
        );
        rgba.Success.Should().BeTrue($"'{color}' must be a hex or rgba colour");
        double D(int g) => double.Parse(rgba.Groups[g].Value, CultureInfo.InvariantCulture);
        return (D(1), D(2), D(3), rgba.Groups[4].Success ? D(4) : 1);
    }

    private static (double R, double G, double B) Over(
        (double R, double G, double B, double A) top,
        (double R, double G, double B) under
    ) =>
        (
            top.R * top.A + under.R * (1 - top.A),
            top.G * top.A + under.G * (1 - top.A),
            top.B * top.A + under.B * (1 - top.A)
        );

    private static double Luminance((double R, double G, double B) c)
    {
        static double Channel(double v)
        {
            v /= 255;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    public static double Ratio(double a, double b) =>
        (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);

    /// <summary>
    /// The contrast of <paramref name="foreground"/> on <paramref name="background"/>, worst case: a see-through
    /// background is judged over both a black and a white stream, and a see-through foreground over that result.
    /// </summary>
    public static double Worst(string foreground, string background)
    {
        (double R, double G, double B, double A) bg = Parse(background);
        (double R, double G, double B, double A) fg = Parse(foreground);
        double worst = double.MaxValue;
        foreach (
            (double R, double G, double B) stream in new[]
            {
                (0.0, 0.0, 0.0),
                (255.0, 255.0, 255.0),
            }
        )
        {
            (double R, double G, double B) solidBg = Over(bg, stream);
            (double R, double G, double B) solidFg = Over(fg, solidBg);
            worst = Math.Min(worst, Ratio(Luminance(solidFg), Luminance(solidBg)));
        }
        return worst;
    }
}

/// <summary>
/// Chat Box against the six rules: the anchor stays still, more messages never shrink the text, chat and names are
/// at least 24 px at 1080p and nothing is under 18 px, the panels are nearly solid with 4.5:1 contrast, there is
/// one theme setting, and saved settings keep working.
/// </summary>
public sealed class ChatBoxRedesignTests
{
    private const double MinChatPx = 24;
    private const double MinAnyPx = 18;
    private const double MinPanelOpacity = 0.92;
    private const double MinContrast = 4.5;

    private static readonly string Asset = ThemeContrast.LoadResource("chat_box.vue");
    private static readonly FirstPartyWidgetDefinition Chat = FirstPartyWidgetCatalogue.Find(
        "chat_box"
    )!;
    private static readonly WidgetSettingsSchema Schema =
        new WidgetSettingsSchemaProvider().GetByKey("chat_box")!;

    private static string Rule(string selector)
    {
        MatchCollection matches = Regex.Matches(
            Asset,
            @"(?m)^" + Regex.Escape(selector) + @"\s*\{([^}]*)\}"
        );
        matches.Should().NotBeEmpty($"the style rule '{selector}' must exist");
        return string.Join("\n", matches.Select(m => m.Groups[1].Value));
    }

    private static string Styles => Asset[Asset.IndexOf("<style", StringComparison.Ordinal)..];

    public static TheoryData<string> Themes => [.. FirstPartyWidgetCatalogue.Themes];

    // ── one theme setting ─────────────────────────────────────────────────

    [Fact]
    public void There_is_exactly_one_theme_setting_the_shared_overlay_theme()
    {
        Schema
            .Fields.Select(f => f.Key)
            .Should()
            .Contain(FirstPartyWidgetCatalogue.ThemeSettingKey);
        Schema.Fields.Select(f => f.Key).Should().NotContain("theme");
        Chat.DefaultSettings.Should().NotContainKey("theme");
    }

    [Fact]
    public void The_widget_no_longer_reads_a_second_theme_or_draws_a_theme_class_of_its_own()
    {
        Asset.Should().NotContain("cfg.theme");
        Asset.Should().NotContain("s.theme");
        Asset.Should().NotMatchRegex(@"\.theme-(dark|light|transparent)");
    }

    // ── saved settings keep working ───────────────────────────────────────

    // ── the look is a setting in every theme ──────────────────────────────

    [Fact]
    public void Chat_width_and_line_width_are_settings_with_safe_defaults()
    {
        Chat.DefaultSettings["chatWidth"].Should().Be(630);
        Chat.DefaultSettings["lineWidth"].Should().Be("theme");

        WidgetSettingsField width = Schema.Fields.Single(f => f.Key == "chatWidth");
        width.Min.Should().Be(360);
        width.Max.Should().Be(1920);
        Schema
            .Fields.Single(f => f.Key == "lineWidth")
            .Options!.Select(o => o.Value)
            .Should()
            .Equal("theme", "equal", "fit");
    }

    // Owner 2026-11-30: "both? as an option". The paint goes on the name letters or fills the name tag.
    [Fact]
    public void The_7tv_paint_style_is_a_setting_that_starts_on_the_name()
    {
        Chat.DefaultSettings["paintStyle"].Should().Be("name");
        Schema
            .Fields.Single(f => f.Key == "paintStyle")
            .Options!.Select(o => o.Value)
            .Should()
            .Equal("name", "tag");
        Asset.Should().Contain("s.paintStyle === 'name' || s.paintStyle === 'tag'");
    }

    // Twitch's own badges show a chatter's role. A line gets no colored role edge, and Classic gets no colored border.
    [Fact]
    public void A_line_has_no_role_stripe_and_classic_has_no_colored_border()
    {
        Chat.DefaultSettings.Should().NotContainKey("roleStripe");
        Schema.Fields.Should().NotContain(f => f.Key == "roleStripe");
        Asset.Should().NotContainAny("roleStripe", "data-stripe", "border-left");

        Match classic = Regex.Match(
            Styles,
            @"\.nnz-chatbox\[data-look='classic'\] \.line \{(?<rules>[^}]*)\}"
        );
        classic.Success.Should().BeTrue();
        classic.Groups["rules"].Value.Should().Contain("border: none;");
        classic.Groups["rules"].Value.Should().NotContain("background");
    }

    // ── text never shrinks, never small ───────────────────────────────────

    [Fact]
    public void The_default_font_size_is_the_chat_minimum_and_the_field_cannot_go_below_it()
    {
        Chat.DefaultSettings["fontSize"].Should().Be((int)MinChatPx);
        Schema.Fields.Single(f => f.Key == "fontSize").Min.Should().Be(MinChatPx);
        Asset.Should().Contain("fontSize: 24");
        Asset.Should().Contain("Math.max(24,");
    }

    [Fact]
    public void The_font_size_never_depends_on_how_many_messages_there_are()
    {
        Match root = Regex.Match(Asset, @"const rootStyle = computed[\s\S]*?\n\}\)");
        root.Success.Should().BeTrue();
        root.Value.Should().NotContain("lines.value");
        root.Value.Should().NotContain("maxMessages");
        Styles.Should().NotContain("--nnz-z");
        // The only zoom is the streamer's own "Size (%)" setting, never anything computed from the lines.
        Regex
            .Matches(Styles, @"zoom: var\([^)]*\)")
            .Select(m => m.Value)
            .Should()
            .OnlyContain(v => v == "zoom: var(--nnz-scale)");
        Asset.Should().NotContain("nnz-zoomed");
    }

    // A source-text guard only. The real 5/8/12-message render (computed sizes, clipping, anchor edge) is
    // dashboard/scripts/chat-box-render-check.mjs, run in headless Chromium.
    [Fact]
    public void Every_text_size_in_the_styles_is_a_fixed_em_of_the_setting_and_at_least_18_px()
    {
        double root = MinChatPx;
        foreach (Match em in Regex.Matches(Styles, @"font-size:\s*([\d.]+)em"))
            (double.Parse(em.Groups[1].Value, CultureInfo.InvariantCulture) * root)
                .Should()
                .BeGreaterThanOrEqualTo(MinAnyPx, $"'{em.Value}' at the {root} px chat size");
        foreach (Match px in Regex.Matches(Styles, @"font-size:\s*([\d.]+)px"))
            double.Parse(px.Groups[1].Value, CultureInfo.InvariantCulture)
                .Should()
                .BeGreaterThanOrEqualTo(MinChatPx, $"'{px.Value}' is a fixed size");
    }

    [Fact]
    public void Names_and_the_text_are_at_least_the_chat_size_and_no_fixed_12_px_text_is_left()
    {
        Rule(".name").Should().NotContain("font-size");
        Rule(".body").Should().NotContain("font-size");
        Rule(".pron").Should().NotContain("12px");
        Styles.Should().NotMatchRegex(@"font-size:\s*(1[0-9]|[0-9])px");
        Rule(".nnz-placed.nnz-chatbox").Should().Contain("font-size: 1em");
    }

    // A source-text guard only: overflow is measured by geometry because Chromium reports scrollHeight equal to
    // clientHeight for a bottom-packed flex list. Behaviour is proven by chat-box-render-check.mjs.
    [Fact]
    public void Overflow_is_measured_by_geometry_never_by_scrollHeight_and_the_drop_loop_is_bounded()
    {
        string drop = Regex.Match(Asset, @"function dropOverflow[\s\S]*?\n\}").Value;
        drop.Should().NotBeEmpty();
        drop.Should().NotContain("scrollHeight");
        drop.Should().Contain("lines.value.length <= 1");
        drop.Should().Contain("budget");
        drop.Should().Contain("lines.value.slice(1)");
        Asset.Should().Contain("offsetTop");
    }

    // ── the anchor stays still ────────────────────────────────────────────

    [Fact]
    public void The_widget_turns_the_whole_page_fit_off_in_its_defaults()
    {
        Asset.Should().Contain(FirstPartyWidgetCatalogue.FixedOverlayMarker);
        Chat.DefaultSettings["anchor"].Should().Be("bottom-left");
    }

    [Fact]
    public void The_list_is_pinned_to_its_anchor_on_all_nine_places_with_no_zoom()
    {
        string list = Rule(".nnz-placed.nnz-chatbox");
        list.Should().Contain("width: 100%");
        list.Should().Contain("height: 100%");
        list.Should().Contain("display: flex");
        list.Should().Contain("justify-content: flex-start");
        // The anchor alone places the stack; the flow only orders the messages.
        Rule(".nnz-chatbox[data-anchor^='bottom'] .line.is-first")
            .Should()
            .Contain("margin-top: auto");
        Rule(".nnz-chatbox[data-anchor$='left']").Should().Contain("align-items: flex-start");
        Rule(".nnz-chatbox[data-anchor$='right']").Should().Contain("align-items: flex-end");
    }

    // ── nearly solid panels ───────────────────────────────────────────────

    [Fact]
    public void The_background_opacity_defaults_nearly_solid_and_cannot_be_set_below_it()
    {
        ((double)Chat.DefaultSettings["backgroundOpacity"])
            .Should()
            .BeGreaterThanOrEqualTo(MinPanelOpacity);
        Schema.Fields.Single(f => f.Key == "backgroundOpacity").Min.Should().Be(MinPanelOpacity);
        Asset.Should().Contain("Math.max(0.92,");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Every_theme_panel_is_nearly_solid(string theme)
    {
        (double R, double G, double B, double A) surface = ThemeContrast.Parse(
            ThemeContrast.Resolve(ThemeContrast.Tokens(theme), "surface")
        );
        surface.A.Should().BeGreaterThanOrEqualTo(MinPanelOpacity);
    }

    // ── 4.5:1 contrast ────────────────────────────────────────────────────

    [Theory]
    [MemberData(nameof(Themes))]
    public void Text_and_quiet_text_read_on_the_panel_at_4_5_to_1(string theme)
    {
        Dictionary<string, string> t = ThemeContrast.Tokens(theme);
        string surface = ThemeContrast.Resolve(t, "surface");

        ThemeContrast
            .Worst(ThemeContrast.Resolve(t, "text"), surface)
            .Should()
            .BeGreaterThanOrEqualTo(MinContrast);
        ThemeContrast
            .Worst(ThemeContrast.Resolve(t, "muted"), surface)
            .Should()
            .BeGreaterThanOrEqualTo(MinContrast);
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void The_bits_chip_reads_on_its_own_tile_at_4_5_to_1(string theme)
    {
        Dictionary<string, string> t = ThemeContrast.Tokens(theme);

        ThemeContrast
            .Worst(ThemeContrast.Resolve(t, "chip-text"), ThemeContrast.Resolve(t, "chip-bg"))
            .Should()
            .BeGreaterThanOrEqualTo(MinContrast);
        Rule(".line-cheer-bits")
            .Should()
            .Contain("var(--nnz-chip-bg)")
            .And.Contain("var(--nnz-chip-text)");
    }

    [Fact]
    public void The_contrast_helper_matches_known_values()
    {
        ThemeContrast.Worst("#000000", "#ffffff").Should().BeApproximately(21, 0.01);
        ThemeContrast.Worst("#777777", "#ffffff").Should().BeApproximately(4.48, 0.02);
    }

    [Fact]
    public void A_background_the_streamer_picks_still_gets_black_or_white_text_by_contrast()
    {
        Asset.Should().Contain("readableTextColor([bg])");
        Asset.Should().Contain("Math.max(0.92, cfg.backgroundOpacity)");
    }
}
