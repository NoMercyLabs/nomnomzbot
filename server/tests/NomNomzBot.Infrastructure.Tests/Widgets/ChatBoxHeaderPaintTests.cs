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
        "headColors",
        "headStyle",
        "nameStyle",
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
            @"(?<=[\w\)])\s*:\s*(?:string\[\]|number\[\]|Record<string, string>|ChatLine|string|number|boolean)(?=[,\)=\s])",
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

    [Theory]
    [InlineData("#9146ff", "#ffffff")]
    [InlineData("#ffff00", "#000000")]
    [InlineData("#1A1A66", "#ffffff")]
    public void The_twitch_color_fills_the_tag_and_the_text_is_picked_by_contrast(
        string color,
        string ink
    )
    {
        IDictionary<string, object> tag = Style(
            BuildEngine("sticker"),
            "headStyle",
            Line(color, null)
        );

        tag["background-color"].Should().Be(color);
        tag["color"].Should().Be(ink);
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

        tag["background-color"].Should().Be("#ffff00");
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
