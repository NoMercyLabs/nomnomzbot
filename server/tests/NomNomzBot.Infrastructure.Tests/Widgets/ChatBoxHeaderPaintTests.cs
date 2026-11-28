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
/// Proves chat_box.vue colours only the name TEXT with the chatter's colour (a 7TV paint's first colour while paints
/// are on, else the Twitch name colour) and never draws a coloured bar behind it. The real <c>nameStyle</c> and
/// <c>headColors</c> are extracted verbatim from the shipped embedded asset and run in a Jint engine.
/// </summary>
public sealed class ChatBoxHeaderPaintTests
{
    private static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly string[] Functions = ["headColors", "nameStyle"];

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

    private static Engine BuildEngine(bool paintsOn = true)
    {
        string source = LoadChatBoxAsset();
        Engine engine = new();
        engine.Execute($"var cfg = {{ showSevenTvPaints: {(paintsOn ? "true" : "false")} }};");
        foreach (string name in Functions)
            engine.Execute(StripTypes(ExtractFunction(source, name)));
        return engine;
    }

    private static IDictionary<string, object> HeadStyle(Engine engine, object line)
    {
        engine.SetValue("__lineJson", JsonSerializer.Serialize(line, CamelCase));
        return (IDictionary<string, object>)
            engine.Evaluate("nameStyle(JSON.parse(__lineJson))").ToObject()!;
    }

    private static object Line(string? twitchColor, object? paint) =>
        new { Color = twitchColor ?? "", Paint = paint };

    [Fact]
    public void A_paint_colours_the_name_text_and_never_a_bar()
    {
        Engine engine = BuildEngine();
        object paint = new
        {
            BackgroundImage = "linear-gradient(90deg, #FE019A 0%, #00ff00 100%)",
            Color = (string?)null,
        };

        IDictionary<string, object> style = HeadStyle(engine, Line("#ff0000", paint));

        style.Keys.Should().BeEquivalentTo(["color"]);
        style["color"].ToString().Should().Contain("#FE019A").And.Contain("var(--nnz-text)");
    }

    [Fact]
    public void Without_a_paint_the_twitch_colour_colours_the_name()
    {
        IDictionary<string, object> style = HeadStyle(BuildEngine(), Line("#9146ff", null));

        style.Keys.Should().BeEquivalentTo(["color"]);
        style["color"].ToString().Should().Contain("#9146ff");
    }

    [Fact]
    public void With_paints_off_the_twitch_colour_wins()
    {
        object paint = new
        {
            BackgroundImage = "linear-gradient(#FE019A, #00ff00)",
            Color = (string?)null,
        };

        IDictionary<string, object> style = HeadStyle(
            BuildEngine(paintsOn: false),
            Line("#ffff00", paint)
        );

        style["color"].ToString().Should().Contain("#ffff00");
    }

    [Fact]
    public void No_colour_at_all_leaves_the_name_unstyled()
    {
        HeadStyle(BuildEngine(), Line(null, null)).Should().BeEmpty();
    }

    [Fact]
    public void The_asset_has_no_coloured_header_bar()
    {
        string source = LoadChatBoxAsset();
        source.Should().NotContain("head-colored");
        source.Should().NotContain("headStyle");
    }
}
