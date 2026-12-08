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
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Every first-party widget opens with a header that invites the streamer to change it, and its first tip names
/// code that is really in the file.
/// </summary>
public sealed class FirstPartyWidgetHeaderTests
{
    private const string AssetPrefix = "NomNomzBot.Infrastructure.Content.Widgets.Assets.";

    private static readonly Regex Tip = new(
        @"find (?<selector>\.[\w-]+)[^.]*?\schange [^.]*?from (?<value>\d+px(?: \d+px)?) to ",
        RegexOptions.CultureInvariant
    );

    public static TheoryData<string> Assets()
    {
        TheoryData<string> names = [];
        IEnumerable<string> resources = typeof(FirstPartyWidgetCatalogueSeeder)
            .Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(AssetPrefix) && name.EndsWith(".vue"));
        foreach (string name in resources)
            names.Add(name);
        return names;
    }

    [Theory]
    [MemberData(nameof(Assets))]
    public void A_first_party_widget_opens_with_the_make_it_your_own_header(string resource)
    {
        string source = Load(resource);
        int end = source.IndexOf("-->", StringComparison.Ordinal);

        source.Should().StartWith("<!--");
        string header = source[..end];
        header.Should().Contain("Have fun making changes to this file and make it your own!");
        header.Should().Contain("Try this first:");
        header.Should().Contain("SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0");
    }

    [Theory]
    [MemberData(nameof(Assets))]
    public void The_first_tip_names_a_style_rule_that_holds_the_old_value(string resource)
    {
        string source = Load(resource);
        int end = source.IndexOf("-->", StringComparison.Ordinal);
        Match tip = Tip.Match(source[..end]);
        if (!tip.Success)
            return;

        string selector = Regex.Escape(tip.Groups["selector"].Value);
        string value = Regex.Escape(tip.Groups["value"].Value);
        int style = source.IndexOf("<style", end, StringComparison.Ordinal);

        source[style..]
            .Should()
            .MatchRegex($@"{selector} \{{[^}}]*\b{value}", "the tip must be true");
    }

    private static string Load(string resource)
    {
        Assembly assembly = typeof(FirstPartyWidgetCatalogueSeeder).Assembly;
        using System.IO.Stream stream =
            assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"The embedded asset '{resource}' is missing.");
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }
}
