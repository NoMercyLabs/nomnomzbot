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
/// Proves how chat_box.vue wears a chatter's color. Sticker, Ink and Print put the real 7TV paint (or the Twitch name
/// color) on the name tag, with black or white text picked by contrast. Classic is the first chat box: no tag fill,
/// the name text itself takes the color. The real <c>headStyle</c>, <c>nameStyle</c> and their helpers are extracted
/// verbatim from the shipped embedded asset and run in a Jint engine.
/// </summary>
public sealed class ChatBoxHeaderPaintTests
{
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
    ];

    private static string LoadChatBoxAsset()
    {
        Assembly assembly = typeof(FirstPartyWidgetCatalogueSeeder).Assembly;
        const string resourceName = "NomNomzBot.Infrastructure.Content.Widgets.Assets.chat_box.vue";
        using System.IO.Stream? stream = assembly.GetManifestResourceStream(resourceName);
        stream.Should().NotBeNull($"the embedded asset '{resourceName}' should exist");
        using StreamReader reader = new(stream!);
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
            @"(?<=[\w\)])\s*:\s*(?:string\[\]|number\[\]|Record<string, string>|ChatLine|string|number|boolean|unknown)(?=[,\)=\s])",
            ""
        );
    }

    private static Engine BuildEngine(string theme, bool paintsOn = true)
    {
        string source = LoadChatBoxAsset();
        Engine engine = new();
        engine.Execute(
            $"var cfg = {{ overlayTheme: '{theme}', showSevenTvPaints: {(paintsOn ? "true" : "false")} }};"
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

    private static object Paint(string? gradient, string? color) =>
        new { BackgroundImage = gradient, Color = color };

    [Theory]
    [InlineData("sticker")]
    [InlineData("ink")]
    [InlineData("print")]
    public void A_7tv_paint_fills_the_name_tag_exactly_as_7tv_defines_it(string theme)
    {
        Engine engine = BuildEngine(theme);
        object line = Line("#ff0000", Paint(CityLights, "#FE019AFF"));

        IDictionary<string, object> tag = Style(engine, "headStyle", line);

        tag["background-image"].Should().Be(CityLights);
        tag.Keys.Should()
            .NotContain(["background-size", "background-position", "background-color"]);
        tag["color"].Should().Be("#000000");
        tag["-webkit-text-fill-color"].Should().Be("#000000");
        Style(engine, "nameStyle", line).Should().BeEmpty("the tag carries the color");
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
