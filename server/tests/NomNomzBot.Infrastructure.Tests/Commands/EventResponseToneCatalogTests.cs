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

using FluentAssertions;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Templating.Parsing;

namespace NomNomzBot.Infrastructure.Tests.Commands;

/// <summary>
/// Proves the content contract of <see cref="EventResponseToneCatalog"/>: every event ships all five tones
/// with 1–4 lines, no tone ever uses a placeholder its Informative lines lack (so a tone can never print a
/// raw <c>{token}</c>), the voices hold (Hype uppercase, Chill lowercase), and picking never repeats a line
/// back to back.
/// </summary>
public sealed class EventResponseToneCatalogTests
{
    public static TheoryData<string> Events() => [.. EventResponseToneCatalog.EventTypes];

    [Fact]
    public void The_catalogue_covers_the_events_that_ship_on_the_poll_result_the_moderation_notices_and_the_ad_break_and_all_are_real_event_types()
    {
        EventResponseToneCatalog
            .EventTypes.Should()
            .HaveCount(20)
            .And.Contain("engagement.modiversary")
            .And.Contain("channel.clip.created")
            .And.Contain("stream.online")
            .And.Contain("channel.poll.end")
            .And.Contain("channel.ban")
            .And.Contain("channel.unban")
            .And.Contain("channel.moderator.add")
            .And.Contain("channel.moderator.remove")
            .And.Contain("channel.ad_break.begin")
            .And.Contain("channel.ad_break.end")
            .And.Contain("channel.ad_break.upcoming");
        EventResponseToneCatalog
            .EventTypes.Should()
            .OnlyContain(e => EventResponsePresetCatalog.EventTypes.Contains(e));
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void Every_event_has_one_to_four_lines_in_each_of_the_five_tones(string eventType)
    {
        foreach (string tone in PersonalityTone.All)
            EventResponseToneCatalog
                .Get(tone, eventType)
                .Should()
                .HaveCountGreaterThanOrEqualTo(1, $"{eventType}/{tone}")
                .And.HaveCountLessThanOrEqualTo(4, $"{eventType}/{tone}");
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void Every_tone_uses_only_placeholders_the_informative_lines_use(string eventType)
    {
        HashSet<string> allowed =
        [
            .. EventResponseToneCatalog
                .Get(PersonalityTone.Informative, eventType)
                .SelectMany(line => TemplateTree.StaticPlaceholders(TemplateParser.Parse(line)))
                .Select(token => token.StaticContent),
        ];

        foreach (string tone in PersonalityTone.All)
        {
            HashSet<string> used =
            [
                .. EventResponseToneCatalog
                    .Get(tone, eventType)
                    .SelectMany(line => TemplateTree.StaticPlaceholders(TemplateParser.Parse(line)))
                    .Select(token => token.StaticContent),
            ];

            used.Should()
                .BeSubsetOf(allowed, $"{eventType}/{tone} must not introduce a placeholder");
        }
    }

    [Theory]
    [InlineData("friendly")]
    [InlineData("sassy")]
    [InlineData("hype")]
    [InlineData("chill")]
    public void A_named_gift_received_line_names_the_gifter_so_it_never_reads_as_anonymous(
        string tone
    )
    {
        foreach (
            string line in EventResponseToneCatalog.Get(tone, "channel.subscription.gift.received")
        )
            line.Should().Contain("{gifter}", $"a named gifter must be credited in: {line}");
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void Every_event_line_that_carries_also_said_ends_with_it(string eventType)
    {
        foreach (string tone in PersonalityTone.All)
        foreach (string line in EventResponseToneCatalog.Get(tone, eventType))
            if (line.Contains("{also_said}", StringComparison.Ordinal))
                line.Should()
                    .EndWith("{also_said}", "the clause starts with a space and closes the line");
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void Hype_lines_are_uppercase_and_chill_lines_are_lowercase(string eventType)
    {
        foreach (string line in EventResponseToneCatalog.Get(PersonalityTone.Hype, eventType))
        {
            string spoken = string.Concat(
                TemplateParser.Parse(line).OfType<TextNode>().Select(text => text.Text)
            );

            spoken.Should().Be(spoken.ToUpperInvariant(), line);
        }

        foreach (string line in EventResponseToneCatalog.Get(PersonalityTone.Chill, eventType))
        {
            string spoken = string.Concat(
                TemplateParser.Parse(line).OfType<TextNode>().Select(text => text.Text)
            );

            spoken.Should().Be(spoken.ToLowerInvariant(), line);
        }
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void A_picked_line_is_never_the_one_picked_last_time(string eventType)
    {
        string? previous = EventResponseToneCatalog.Pick(PersonalityTone.Sassy, eventType);

        for (int i = 0; i < 100; i++)
        {
            string? next = EventResponseToneCatalog.Pick(PersonalityTone.Sassy, eventType);
            next.Should().NotBeNull().And.NotBe(previous);
            previous = next;
        }
    }

    [Fact]
    public void An_event_outside_the_catalogue_has_no_lines_and_nothing_to_pick()
    {
        EventResponseToneCatalog.Get(PersonalityTone.Sassy, "stream.offline").Should().BeEmpty();
        EventResponseToneCatalog.Pick(PersonalityTone.Sassy, "stream.offline").Should().BeNull();
        EventResponseToneCatalog.FirstInformative("stream.offline").Should().BeNull();
    }

    [Fact]
    public void An_unknown_or_blank_tone_falls_back_to_the_informative_lines()
    {
        IReadOnlyList<string> informative = EventResponseToneCatalog.Get(
            PersonalityTone.Informative,
            "channel.follow"
        );

        EventResponseToneCatalog.Get(null, "channel.follow").Should().Equal(informative);
        EventResponseToneCatalog.Get("robotic", "channel.follow").Should().Equal(informative);
    }

    [Fact]
    public void Admin_text_replaces_the_tone_lines_and_blank_admin_text_does_not()
    {
        EventResponseToneCatalog
            .FollowingLines("Thanks {user}!", PersonalityTone.Sassy, "channel.follow")
            .Should()
            .Equal("Thanks {user}!");
        EventResponseToneCatalog
            .FollowingLines("  ", PersonalityTone.Sassy, "channel.follow")
            .Should()
            .Equal(EventResponseToneCatalog.Get(PersonalityTone.Sassy, "channel.follow"));
    }
}
