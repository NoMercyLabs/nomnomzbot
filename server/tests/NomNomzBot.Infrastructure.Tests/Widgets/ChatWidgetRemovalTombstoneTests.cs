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
/// Pins the first-party chat widgets' last defence against a removal notice that arrives before its line: a
/// removed message id and a purged chatter are remembered, and a later "ChatMessage" that matches is dropped
/// before it is drawn. The widget source is the artifact: the guard must sit at the top of the chat handler,
/// and each removal handler must write its tombstone before it filters the drawn lines.
/// </summary>
public sealed class ChatWidgetRemovalTombstoneTests
{
    public static TheoryData<string> Widgets => new() { "chat_box", "chat_overlay" };

    private static string Source(string widget)
    {
        if (widget == "chat_overlay")
            return FirstPartyWidgetBundles.Read("chat_overlay")["index.vue"];

        Assembly assembly = typeof(FirstPartyWidgetCatalogueSeeder).Assembly;
        using System.IO.Stream? stream = assembly.GetManifestResourceStream(
            "NomNomzBot.Infrastructure.Content.Widgets.Assets.chat_box.vue"
        );
        stream.Should().NotBeNull();
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    private static string Body(string source, string function)
    {
        Match start = Regex.Match(source, @"function " + function + @"\([^)]*\): void \{");
        start.Success.Should().BeTrue($"{function} must exist");
        int end = source.IndexOf("\n}", start.Index, StringComparison.Ordinal);
        return source[start.Index..end];
    }

    [Theory]
    [MemberData(nameof(Widgets))]
    public void A_chat_line_matching_a_removed_message_or_purged_chatter_is_dropped_on_arrival(
        string widget
    )
    {
        string chat = Body(Source(widget), "onChat");

        chat.Should().Contain("isBuried(");
        chat.IndexOf("isBuried(", StringComparison.Ordinal)
            .Should()
            .BeLessThan(
                chat.IndexOf("const line", StringComparison.Ordinal),
                "the guard runs before the line is built"
            );
    }

    [Theory]
    [MemberData(nameof(Widgets))]
    public void A_removed_message_id_is_remembered_for_two_minutes_before_the_drawn_lines_are_filtered(
        string widget
    )
    {
        string source = Source(widget);
        string deleted = Body(source, "onMessageDeleted");

        source.Should().Contain("TOMBSTONE_MESSAGE_MS = 2 * 60 * 1000");
        deleted.Should().Contain("bury(goneMessages, id, TOMBSTONE_MESSAGE_MS)");
        deleted
            .IndexOf("bury(", StringComparison.Ordinal)
            .Should()
            .BeLessThan(deleted.IndexOf("filter(", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("chat_box", "clearPerson")] // shared by the purge and the retract
    [InlineData("chat_overlay", "onUserMessagesCleared")]
    public void A_purged_chatter_is_remembered_before_the_drawn_lines_are_filtered(
        string widget,
        string function
    )
    {
        string purged = Body(Source(widget), function);

        purged.Should().MatchRegex(@"bury\(goneUsers, \w+, TOMBSTONE_USER_MS\)");
        purged
            .IndexOf("bury(", StringComparison.Ordinal)
            .Should()
            .BeLessThan(purged.IndexOf("filter(", StringComparison.Ordinal));
    }
}
