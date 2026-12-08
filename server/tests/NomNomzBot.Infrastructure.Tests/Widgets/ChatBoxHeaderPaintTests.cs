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
using System.Text.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Jint;
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Proves how chat_box.vue wears a chatter's color. In Sticker, Ink and Print a 7TV gradient or picture paint sits on
/// the name letters or fills the name tag, by the <c>paintStyle</c> setting, and a flat color fills the tag. Classic
/// is the first chat box: no tag fill, the name text itself takes the color. The real style functions are extracted
/// verbatim from the shipped embedded asset and run in a Jint engine.
/// </summary>
public sealed class ChatBoxHeaderPaintTests
{
    private const string Glow = "0px 0px 4px #FF00BBFF";

    private const string CityLights =
        "linear-gradient(360deg, #FE019AFF 25%, #FC708EFF 40%, #F5A67CFF 50%, #E7D45EFF 59%, #CFFF04FF 80%)";

    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly string[] Functions =
    [
        "hexLuminance",
        "contrastRatio",
        "readableTextColor",
        "tagColor",
        "headColors",
        "headStyle",
        "nameStyle",
        "hexColor",
        "mentionStyle",
        "liftColor",
        "mapStops",
        "paintImage",
        "paintGlow",
        "inkStyle",
    ];

    private static string LoadChatBoxAsset()
    {
        Assembly assembly = typeof(FirstPartyWidgetCatalogueSeeder).Assembly;
        const string resourceName = "NomNomzBot.Infrastructure.Content.Widgets.Assets.chat_box.vue";
        using System.IO.Stream? stream = assembly.GetManifestResourceStream(resourceName);
        stream.Should().NotBeNull($"the embedded asset '{resourceName}' should exist");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private static string ExtractFunction(string source, string functionName)
    {
        Match start = Regex.Match(source, $@"function\s+{Regex.Escape(functionName)}\s*\(");
        start.Success.Should().BeTrue($"'{functionName}' must exist in chat_box.vue");

        int braceOpen = source.IndexOf('{', source.IndexOf(')', start.Index));
        int depth = 0;
        int i = braceOpen;
        for (; i < source.Length; i++)
        {
            if (source[i] == '{')
                depth++;
            else if (source[i] == '}')
            {
                depth--;
                if (depth == 0)
                    break;
            }
        }
        i.Should().BeLessThan(source.Length, $"'{functionName}' body must close its braces");
        return source[start.Index..(i + 1)];
    }

    // Strips the small set of TS annotations these helpers use so Jint (a plain ES engine) can parse them.
    private static string StripTypes(string text)
    {
        string noReturn = Regex.Replace(
            text,
            @"\)\s*:\s*(?:string\[\]|Record<string, string>|string|number)\s*\{",
            ") {"
        );
        return Regex.Replace(
            noReturn,
            @"(?<=[\w\)])\s*:\s*(?:string\[\]|number\[\]|Record<string, string>|ChatLine|MaybeText|string|number|boolean)(?=[,\)=\s])",
            ""
        );
    }

    private static Engine BuildEngine(
        string theme,
        bool paintsOn = true,
        string paintStyle = "name"
    )
    {
        string source = LoadChatBoxAsset();
        Engine engine = new();
        engine.Execute(
            $"var shared = {{ overlayTheme: '{theme}' }}; var settings = {{ showSevenTvPaints: {(paintsOn ? "true" : "false")}, paintStyle: '{paintStyle}' }};"
        );
        foreach (string name in Functions)
            engine.Execute(StripTypes(ExtractFunction(source, name)));
        return engine;
    }

    private static IDictionary<string, object> Style(Engine engine, string function, object line)
    {
        engine.SetValue("__lineJson", JsonSerializer.Serialize(line, CamelCase));
        return (IDictionary<string, object>)
            engine.Evaluate($"{function}(JSON.parse(__lineJson))").ToObject()!;
    }

    private static object Line(string? twitchColor, object? paint) =>
        new { Color = twitchColor ?? "", Paint = paint };

    private static object Paint(string? gradient, string? color, string? shadow = null) =>
        new
        {
            BackgroundImage = gradient,
            Color = color,
            TextShadow = shadow,
        };

    [Theory]
    [InlineData("sticker")]
    [InlineData("ink")]
    [InlineData("print")]
    public void By_default_a_7tv_paint_sits_on_the_letters_of_a_dark_tag_with_its_glow(string theme)
    {
        Engine engine = BuildEngine(theme);
        object line = Line("#ff0000", Paint(CityLights, "#FE019AFF", Glow));

        IDictionary<string, object> tag = Style(engine, "headStyle", line);
        tag["background-color"].Should().Be("#15131a");
        tag["color"].Should().Be("#ffffff");
        tag.Keys.Should().NotContain(["background-image", "filter"]);

        IDictionary<string, object> letters = Style(engine, "inkStyle", line);
        letters["background-image"].Should().Be(CityLights, "it already reads on the dark tag");
        letters["-webkit-background-clip"].Should().Be("text");
        letters["background-clip"].Should().Be("text");
        letters["-webkit-text-fill-color"].Should().Be("transparent");

        Style(engine, "nameStyle", line)["filter"]
            .Should()
            .Be("drop-shadow(0px 0px 4px #FF00BBFF)");
    }

    [Fact]
    public void A_dark_paint_is_lifted_until_its_letters_read_on_the_dark_tag()
    {
        object line = Line(
            null,
            Paint("linear-gradient(90deg, #000080FF 0%, #8b000080 100%)", null)
        );

        string image = Style(BuildEngine("sticker"), "inkStyle", line)["background-image"]
            .ToString()!;

        MatchCollection stops = Regex.Matches(image, "#[0-9a-f]{8}", RegexOptions.IgnoreCase);
        stops.Should().HaveCount(2);
        foreach (Match stop in stops)
            ThemeContrast.Worst(stop.Value[..7], "#15131a").Should().BeInRange(4.5, 4.8);
        stops[1].Value.Should().EndWith("80", "the stop keeps its transparency");
        image.Should().Contain(" 0%").And.Contain(" 100%");
    }

    [Theory]
    [InlineData("sticker")]
    [InlineData("ink")]
    [InlineData("print")]
    public void As_a_tag_fill_a_paint_is_darkened_blended_softly_and_keeps_its_glow(string theme)
    {
        Engine engine = BuildEngine(theme, paintStyle: "tag");
        object line = Line("#ff0000", Paint(CityLights, "#FE019AFF", Glow));

        IDictionary<string, object> tag = Style(engine, "headStyle", line);

        string image = tag["background-image"].ToString()!;
        image.Should().StartWith("linear-gradient(360deg, #").And.NotContain("%");
        MatchCollection stops = Regex.Matches(image, "#[0-9a-f]{8}", RegexOptions.IgnoreCase);
        stops.Should().HaveCount(5);
        foreach (Match stop in stops)
            ThemeContrast.Worst(stop.Value[..7], "#ffffff").Should().BeGreaterThanOrEqualTo(5.5);
        tag["color"].Should().Be("#ffffff");
        tag["-webkit-text-fill-color"].Should().Be("#ffffff");
        tag["filter"].Should().Be("drop-shadow(0px 0px 4px #FF00BBFF)");
        Style(engine, "inkStyle", line).Should().BeEmpty("the tag carries the paint");
        Style(engine, "nameStyle", line).Should().BeEmpty();
    }

    [Fact]
    public void A_repeating_paint_keeps_its_stop_positions_in_a_tag_fill()
    {
        object line = Line(
            null,
            Paint("repeating-linear-gradient(90deg, #ff0000ff 0%, #0000ffff 10%)", null)
        );

        Style(BuildEngine("sticker", paintStyle: "tag"), "headStyle", line)["background-image"]
            .ToString()
            .Should()
            .Contain(" 0%")
            .And.Contain(" 10%");
    }

    // Owner 2026-11-30: "the readability of my color is not good enough ... a color correction to keep it a certain
    // brightness to make it work reliably".
    [Theory]
    [InlineData("#ff0055")]
    [InlineData("#ffff00")]
    [InlineData("#00ff7f")]
    [InlineData("#ffffff")]
    [InlineData("#9146ff")]
    public void A_bright_color_is_darkened_until_white_text_reads_and_keeps_its_hue(string color)
    {
        IDictionary<string, object> tag = Style(
            BuildEngine("sticker"),
            "headStyle",
            Line(color, null)
        );

        string fill = tag["background-color"].ToString()!;
        tag["color"].Should().Be("#ffffff");
        ThemeContrast.Worst(fill, "#ffffff").Should().BeInRange(5.5, 6.0);

        // Same hue: the channels keep their ratio in linear light.
        double[] before = Linear(color);
        double[] after = Linear(fill);
        double scale = after.Max() / before.Max();
        for (int i = 0; i < 3; i++)
            after[i].Should().BeApproximately(before[i] * scale, 0.006);
    }

    [Theory]
    [InlineData("#1A1A66")]
    [InlineData("#8b0000")]
    public void A_dark_color_stays_as_it_is_with_white_text(string color)
    {
        IDictionary<string, object> tag = Style(
            BuildEngine("sticker"),
            "headStyle",
            Line(color, null)
        );

        tag["background-color"].Should().Be(color);
        tag["color"].Should().Be("#ffffff");
    }

    private static double[] Linear(string hex) =>
        [
            .. new[] { 1, 3, 5 }.Select(i =>
            {
                double v = Convert.ToInt32(hex.Substring(i, 2), 16) / 255.0;
                return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }),
        ];

    [Fact]
    public void A_mention_color_is_mixed_toward_the_text_color_so_it_reads_on_the_panel()
    {
        Engine engine = BuildEngine("sticker");

        IDictionary<string, object> style =
            (IDictionary<string, object>)engine.Evaluate("mentionStyle('#ff0055')").ToObject()!;

        style["color"].Should().Be("color-mix(in srgb, #ff0055 55%, var(--nnz-text))");
        style["--mention-color"].Should().Be("#ff0055");
    }

    [Fact]
    public void With_paints_off_the_tag_wears_the_twitch_color()
    {
        object line = Line("#ffff00", Paint(CityLights, null));

        IDictionary<string, object> tag = Style(
            BuildEngine("ink", paintsOn: false),
            "headStyle",
            line
        );

        // The yellow Twitch color, darkened, not the paint.
        tag["background-color"].Should().Be("#6c6c00");
        tag.Should().NotContainKey("background-image");
    }

    [Fact]
    public void No_color_leaves_the_tag_to_the_theme()
    {
        Style(BuildEngine("print"), "headStyle", Line(null, null)).Should().BeEmpty();
    }

    [Fact]
    public void Classic_colors_the_name_text_and_fills_no_tag()
    {
        Engine engine = BuildEngine("classic");
        object line = Line("#ff0000", Paint(CityLights, null));

        Style(engine, "headStyle", line).Should().BeEmpty();
        Style(engine, "nameStyle", line)["color"]
            .ToString()
            .Should()
            .Contain("#FE019A")
            .And.Contain("var(--nnz-text)");
    }

    [Fact]
    public void The_name_and_pronouns_sit_in_the_tag()
    {
        LoadChatBoxAsset()
            .Should()
            .MatchRegex(
                "class=\"tag\" :style=\"headStyle\\(l\\)\">\\s*<span class=\"name\"[^\\n]*\\s*<span v-if=\"l\\.pronouns\" class=\"pron\""
            );
    }
}
