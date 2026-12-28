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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Every sized first-party overlay carries one shared layout block (where it sits, how far from that edge, how
/// large) with the place it sits at today as the default, a full-screen overlay carries only the anchor, the two
/// sound-only ones carry none, and the browser source size follows the saved settings. The schema, the catalogue and the
/// pages are the real ones; nothing here is a copy.
/// </summary>
public sealed class WidgetLayoutSettingsTests
{
    // Where each sized overlay sat before the anchor setting existed.
    private static readonly Dictionary<string, string> AnchorToday = new()
    {
        ["alerts"] = "top",
        ["goal_bar"] = "bottom",
        ["labels"] = "bottom-left",
        ["raffle"] = "bottom",
        ["event_ticker"] = "center",
        ["chat_box"] = "bottom-left",
        ["now_playing"] = "bottom-left",
        ["sr_queue"] = "top-right",
        ["media_share"] = "center",
        ["shoutout_clip"] = "center",
        ["tts_caption"] = "bottom",
        ["poll_prediction"] = "left",
        ["redemption_alert"] = "top",
        ["countdown_timer"] = "center",
        ["custom_data"] = "bottom-right",
        ["recent_followers"] = "top-left",
        ["sub_train"] = "top",
        ["socials"] = "bottom-right",
        ["top_cheerers"] = "top-right",
        ["lucky_feather"] = "bottom",
        ["camera_frame"] = "center",
    };

    private static readonly string[] LayoutKeys = ["anchor", "edgeOffset", "scale"];

    private static WidgetSettingsSchema SchemaOf(string key) =>
        new WidgetSettingsSchemaProvider().GetByKey(key)!;

    [Fact]
    public void The_21_sized_overlays_each_have_anchor_edge_offset_and_scale_with_the_place_they_sit_today()
    {
        AnchorToday.Should().HaveCount(21);

        foreach ((string key, string anchor) in AnchorToday)
        {
            WidgetSettingsSchema schema = SchemaOf(key);
            Dictionary<string, WidgetSettingsField> fields = schema.Fields.ToDictionary(f => f.Key);

            fields.Should().ContainKeys(LayoutKeys, key);
            fields["anchor"].Type.Should().Be("select", key);
            fields["anchor"]
                .Options!.Select(o => o.Value)
                .Should()
                .Equal(FirstPartyWidgetCatalogue.Anchors, key);
            fields["anchor"].Default.Should().Be(anchor, key);
            fields["edgeOffset"].Type.Should().Be("number", key);
            fields["edgeOffset"].Default.Should().Be(key == "alerts" ? 86 : 4, key);
            fields["scale"].Default.Should().Be(100, key);
            fields["scale"].Min.Should().Be(50, key);
            fields["scale"].Max.Should().Be(200, key);
        }
    }

    [Theory]
    [InlineData("drop_game", "center")]
    [InlineData("emote_wall", "top")]
    [InlineData("media_pop", "center")]
    [InlineData("raid_recap", "top")]
    [InlineData("scene_brb", "center")]
    [InlineData("scene_ending", "center")]
    [InlineData("scene_starting", "center")]
    [InlineData("stage", "center")]
    public void A_full_screen_overlay_has_only_an_anchor_and_an_older_copy_keeps_its_place(
        string key,
        string today
    )
    {
        Dictionary<string, object> effective = new();

        FirstPartyWidgetCatalogue.KeepPlace(key, new Dictionary<string, object>(), effective);

        SchemaOf(key).Fields.Select(f => f.Key).Intersect(LayoutKeys).Should().Equal("anchor");
        effective.Should().Equal(new Dictionary<string, object> { ["anchor"] = today });
    }

    [Fact]
    public void The_sound_only_overlays_have_no_layout_block()
    {
        foreach (string key in new[] { WidgetKeyAliases.Audio, WidgetKeyAliases.MusicPlayer })
            SchemaOf(key).Fields.Select(f => f.Key).Should().NotContain(LayoutKeys, key);
    }

    [Fact]
    public void The_old_position_setting_is_gone_from_both_schemas()
    {
        SchemaOf("tts_caption").Fields.Select(f => f.Key).Should().NotContain("position");
        SchemaOf("poll_prediction").Fields.Select(f => f.Key).Should().NotContain("position");
    }

    [Fact]
    public void The_default_chat_box_fits_its_5_messages_under_1080_and_extra_messages_or_a_bigger_font_never_grow_it()
    {
        FirstPartyWidgetDefinition chat = FirstPartyWidgetCatalogue.Find("chat_box")!;
        Dictionary<string, object> defaults = new(chat.DefaultSettings);

        ObsBrowserSource basic = FirstPartyWidgetObsSizing.For(chat, defaults);
        ObsBrowserSource sixMessages = FirstPartyWidgetObsSizing.For(
            chat,
            new Dictionary<string, object>(defaults) { ["maxMessages"] = 6 }
        );
        ObsBrowserSource bigFont = FirstPartyWidgetObsSizing.For(
            chat,
            new Dictionary<string, object>(defaults) { ["fontSize"] = 24 }
        );

        defaults["maxMessages"].Should().Be(5);
        basic.Height.Should().BeLessThan(1080);
        basic.Should().Be(chat.ObsSetup, "the catalogue size is the size at the default settings");
        // Part B: the source never grows past its design size. Extra messages are dropped from the top and a
        // bigger font shows fewer lines; the text itself never shrinks to fit more in.
        sixMessages.Height.Should().Be(basic.Height);
        bigFont.Height.Should().Be(basic.Height);
        FirstPartyWidgetObsSizing
            .For(chat, new Dictionary<string, object>(defaults) { ["maxMessages"] = 3 })
            .Height.Should()
            .BeLessThan(basic.Height, "fewer messages need less room");
    }

    [Fact]
    public void The_scale_setting_scales_the_browser_source_and_each_extra_row_adds_its_height()
    {
        FirstPartyWidgetDefinition queue = FirstPartyWidgetCatalogue.Find("sr_queue")!;

        ObsBrowserSource doubled = FirstPartyWidgetObsSizing.For(
            queue,
            new Dictionary<string, object> { ["scale"] = 200 }
        );
        ObsBrowserSource tenRows = FirstPartyWidgetObsSizing.For(
            queue,
            new Dictionary<string, object> { ["count"] = 10 }
        );

        doubled.Width.Should().Be(queue.ObsSetup.Width * 2);
        doubled.Height.Should().Be(queue.ObsSetup.Height * 2);
        // Five more rows of 59.45 px: the queue draws every row the setting asks for.
        tenRows
            .Height.Should()
            .BeInRange(queue.ObsSetup.Height + 297, queue.ObsSetup.Height + 298);
        FirstPartyWidgetObsSizing
            .For(queue, new Dictionary<string, object> { ["count"] = 3 })
            .Height.Should()
            .Be(queue.ObsSetup.Height - 119); // two rows of 59.45 px, rounded up as one size
    }

    // Drawn heights measured in a browser with 12 rows: 704 px for both lists.
    [Theory]
    [InlineData("recent_followers")]
    [InlineData("top_cheerers")]
    public void A_list_of_12_rows_gets_a_source_tall_enough_to_show_them(string key)
    {
        FirstPartyWidgetDefinition list = FirstPartyWidgetCatalogue.Find(key)!;

        ObsBrowserSource source = FirstPartyWidgetObsSizing.For(
            list,
            new Dictionary<string, object> { ["count"] = 12 }
        );

        source.Height.Should().Be(list.ObsSetup.Height + 7 * 60);
    }

    // Owner, 2026-12-01: "this one still resizes to the wrong size, any size sets it back to ~1300px". The bar is
    // drawn `width` screen pixels wide, so the source is that plus the side margins, whatever the scale.
    [Theory]
    [InlineData(1700, 100, 1764)]
    [InlineData(1900, 100, 1964)]
    [InlineData(500, 100, 564)]
    [InlineData(1700, 200, 1764)]
    public void A_ticker_with_its_own_width_gets_a_source_of_that_width_and_its_margins(
        int width,
        int scale,
        int expected
    )
    {
        FirstPartyWidgetDefinition ticker = FirstPartyWidgetCatalogue.Find("event_ticker")!;
        Dictionary<string, object> saved = new()
        {
            ["fullWidth"] = JsonSerializer.SerializeToElement(false),
            ["width"] = JsonSerializer.SerializeToElement(width),
            ["edgeOffset"] = 32,
            ["scale"] = scale,
        };

        FirstPartyWidgetObsSizing.For(ticker, saved).Width.Should().Be(expected);
        FirstPartyWidgetObsSizing.KeepsSourceWidth(ticker, saved).Should().BeFalse();
    }

    // Owner, 2026-12-02: the bot listens for a resize in OBS and the settings follow. The inverse of the rule above.
    [Theory]
    [InlineData(1932, 1868)]
    [InlineData(564, 500)]
    public void A_ticker_resized_in_obs_gets_the_width_that_fits_the_new_source(
        int obsWidth,
        int expectedWidth
    )
    {
        FirstPartyWidgetDefinition ticker = FirstPartyWidgetCatalogue.Find("event_ticker")!;
        Dictionary<string, object> saved = new()
        {
            ["fullWidth"] = false,
            ["width"] = 1300,
            ["edgeOffset"] = 32,
        };

        IReadOnlyDictionary<string, object>? change =
            FirstPartyWidgetObsSizing.SettingsForSourceWidth(ticker, saved, obsWidth);

        change.Should().NotBeNull();
        change
            .Should()
            .ContainSingle()
            .Which.Should()
            .Be(new KeyValuePair<string, object>("width", expectedWidth));
        Dictionary<string, object> after = new(saved) { ["width"] = change["width"] };
        FirstPartyWidgetObsSizing.For(ticker, after).Width.Should().Be(obsWidth);
    }

    [Fact]
    public void A_source_that_already_has_the_computed_width_changes_no_setting()
    {
        FirstPartyWidgetDefinition ticker = FirstPartyWidgetCatalogue.Find("event_ticker")!;
        Dictionary<string, object> saved = new()
        {
            ["fullWidth"] = false,
            ["width"] = 1700,
            ["edgeOffset"] = 32,
        };
        int computed = FirstPartyWidgetObsSizing.For(ticker, saved).Width;

        FirstPartyWidgetObsSizing.SettingsForSourceWidth(ticker, saved, computed).Should().BeNull();
    }

    [Fact]
    public void A_full_width_ticker_and_an_overlay_without_a_typed_width_ignore_the_obs_width()
    {
        FirstPartyWidgetObsSizing
            .SettingsForSourceWidth(
                FirstPartyWidgetCatalogue.Find("event_ticker")!,
                new Dictionary<string, object> { ["fullWidth"] = true },
                1000
            )
            .Should()
            .BeNull();
        FirstPartyWidgetObsSizing
            .SettingsForSourceWidth(
                FirstPartyWidgetCatalogue.Find("sr_queue")!,
                new Dictionary<string, object>(),
                1000
            )
            .Should()
            .BeNull();
    }

    [Fact]
    public void A_chat_box_resized_in_obs_gets_the_chat_width_that_fits_and_never_goes_below_the_minimum()
    {
        FirstPartyWidgetDefinition chat = FirstPartyWidgetCatalogue.Find("chat_box")!;
        Dictionary<string, object> saved = new() { ["edgeOffset"] = 32 };

        IReadOnlyDictionary<string, object>? wide =
            FirstPartyWidgetObsSizing.SettingsForSourceWidth(chat, saved, 900);

        wide.Should().NotBeNull();
        Dictionary<string, object> after = new(saved) { ["chatWidth"] = wide["chatWidth"] };
        FirstPartyWidgetObsSizing.For(chat, after).Width.Should().BeInRange(899, 901);

        FirstPartyWidgetObsSizing
            .SettingsForSourceWidth(chat, saved, 100)!["chatWidth"]
            .Should()
            .Be(360);
    }

    [Fact]
    public void A_full_width_ticker_keeps_the_source_width_the_streamer_set_and_no_other_widget_does()
    {
        FirstPartyWidgetDefinition ticker = FirstPartyWidgetCatalogue.Find("event_ticker")!;

        FirstPartyWidgetObsSizing
            .KeepsSourceWidth(ticker, new Dictionary<string, object> { ["width"] = 1700 })
            .Should()
            .BeTrue("full width is the default");
        FirstPartyWidgetCatalogue
            .All.Where(w => w.Key != "event_ticker")
            .Should()
            .OnlyContain(w => !FirstPartyWidgetObsSizing.KeepsSourceWidth(w, w.DefaultSettings));
    }

    // A chat line is at most chatWidth screen pixels (the chat never zooms), inside 14 px of padding and the side
    // margins on each side.
    [Theory]
    [InlineData(630, 4, 666)]
    [InlineData(630, 32, 722)]
    [InlineData(1200, 32, 1292)]
    [InlineData(360, 32, 452)]
    public void The_chat_box_source_is_as_wide_as_its_chat_width_setting(
        int chatWidth,
        int edge,
        int expected
    )
    {
        FirstPartyWidgetDefinition chat = FirstPartyWidgetCatalogue.Find("chat_box")!;

        FirstPartyWidgetObsSizing
            .For(
                chat,
                new Dictionary<string, object> { ["chatWidth"] = chatWidth, ["edgeOffset"] = edge }
            )
            .Width.Should()
            .Be(expected);
    }

    // "Size (%)" draws the chat bigger: the line width and the padding around it grow, the screen margins do not.
    [Fact]
    public void A_chat_box_at_200_percent_is_twice_as_wide_inside_the_same_margins()
    {
        FirstPartyWidgetDefinition chat = FirstPartyWidgetCatalogue.Find("chat_box")!;

        ObsBrowserSource doubled = FirstPartyWidgetObsSizing.For(
            chat,
            new Dictionary<string, object> { ["scale"] = 200, ["edgeOffset"] = 32 }
        );

        doubled.Width.Should().Be((630 + 28) * 2 + 64);
    }

    [Fact]
    public void The_21_sized_overlays_each_have_four_empty_side_margins_from_0_to_2000()
    {
        foreach (string key in AnchorToday.Keys)
        {
            Dictionary<string, WidgetSettingsField> fields = SchemaOf(key)
                .Fields.ToDictionary(f => f.Key);

            foreach (string side in FirstPartyWidgetCatalogue.MarginSettingKeys)
            {
                fields.Should().ContainKey(side, key);
                (fields[side].Type, fields[side].Default, fields[side].Min, fields[side].Max)
                    .Should()
                    .Be(("number", "", 0, 2000), $"{key}.{side}");
            }
        }
    }

    // Owner, 2026-11-26: "i need to be able to set margin on all sides". A side margin larger than the edge
    // distance moves the box inward, so the browser source grows by that much or the box is cut off.
    [Fact]
    public void A_side_margin_larger_than_the_edge_distance_grows_the_browser_source_by_the_difference()
    {
        FirstPartyWidgetDefinition queue = FirstPartyWidgetCatalogue.Find("sr_queue")!;

        ObsBrowserSource margins = FirstPartyWidgetObsSizing.For(
            queue,
            new Dictionary<string, object>
            {
                ["marginTop"] = 32,
                ["marginRight"] = 32,
                ["marginBottom"] = "",
                ["marginLeft"] = 0,
            }
        );
        ObsBrowserSource biggerEdge = FirstPartyWidgetObsSizing.For(
            queue,
            new Dictionary<string, object> { ["edgeOffset"] = 20 }
        );

        (margins.Width - queue.ObsSetup.Width).Should().Be(28 - 4, "right +28, left -4");
        // The queue is a music card: 378.9 px plus each margin, never less than its 14.5 px shadow.
        margins.Height.Should().Be(426, "378.9 + 32 on top + the shadow below");
        (biggerEdge.Width - queue.ObsSetup.Width).Should().Be(32);
        biggerEdge.Height.Should().Be(419, "378.9 + 20 + 20");
    }

    // Owner, 2026-12-01: "i am now stuck with a widget that is clipped off". The queue card is drawn as wide as
    // the Now Playing card so the two stack as one column, but its source was sized for an older, narrower card.
    [Fact]
    public void The_queue_source_is_as_wide_as_the_now_playing_source_because_their_cards_are_as_wide()
    {
        FirstPartyWidgetDefinition queue = FirstPartyWidgetCatalogue.Find("sr_queue")!;
        FirstPartyWidgetDefinition nowPlaying = FirstPartyWidgetCatalogue.Find("now_playing")!;

        queue.ObsSetup.Width.Should().Be(nowPlaying.ObsSetup.Width);
    }

    // Owner, 2026-12-01: "i want the gap to be 32 pixels and have set both to 16 bottom and top". Margins are the
    // free space around the card only when the source is the card plus the two margins. The card heights are
    // measured in a browser at scale 100. A margin smaller than the theme's shadow (14.5 px in sticker) is raised
    // to it, so the shadow is never cut off.
    [Theory]
    [InlineData("sr_queue", "print", "card", 3, 100, 16, 32, 304)] // 256 + 16 + 32
    [InlineData("sr_queue", "sticker", "card", 5, 200, 16, 32, 819)] // 378.9 x 2 + 29 (shadow beats 16) + 32
    [InlineData("sr_queue", "sticker", "card", 1, 100, 0, 0, 171)] // 141.1 + 14.5 + 14.5
    [InlineData("sr_queue", "classic", "card", 1, 100, 0, 0, 130)] // 129.1, no shadow
    // Now Playing measured again 2026-12-24, after the padding followed the card corner; a card is the pill plus
    // its extra height, and the stored heights round up, so a source never clips.
    [InlineData("now_playing", "print", "card", 3, 100, 16, 32, 192)] // 143.4 + 48
    [InlineData("now_playing", "print", "pill", 3, 100, 32, 16, 185)] // 136.1 + 48
    [InlineData("now_playing", "ink", "card", 3, 100, 32, 32, 198)] // 133.4 + 64
    [InlineData("now_playing", "sticker", "pill", 3, 100, 0, 0, 170)] // 140.1 + 14.5 + 14.5
    public void A_music_card_source_is_the_card_plus_its_top_and_bottom_margins(
        string key,
        string theme,
        string layout,
        int rows,
        int scale,
        int marginTop,
        int marginBottom,
        int height
    )
    {
        FirstPartyWidgetDefinition widget = FirstPartyWidgetCatalogue.Find(key)!;

        ObsBrowserSource source = FirstPartyWidgetObsSizing.For(
            widget,
            new Dictionary<string, object>
            {
                ["overlayTheme"] = theme,
                ["layout"] = layout,
                ["showProgressBar"] = true,
                ["count"] = rows,
                ["scale"] = scale,
                ["edgeOffset"] = 32,
                ["marginTop"] = marginTop,
                ["marginBottom"] = marginBottom,
            }
        );

        source.Height.Should().Be(height);
    }

    [Fact]
    public void The_camera_frame_source_grows_with_the_camera_so_the_frame_is_never_cut()
    {
        FirstPartyWidgetDefinition frame = FirstPartyWidgetCatalogue.Find("camera_frame")!;

        ObsBrowserSource source = FirstPartyWidgetObsSizing.For(
            frame,
            new Dictionary<string, object> { ["width"] = 640, ["height"] = 360 }
        );

        source.Width.Should().Be(frame.ObsSetup.Width + 160);
        source.Height.Should().Be(frame.ObsSetup.Height + 90);
    }

    [Fact]
    public void An_overlay_without_a_layout_block_keeps_its_size_whatever_is_saved()
    {
        FirstPartyWidgetDefinition stage = FirstPartyWidgetCatalogue.Find("stage")!;

        FirstPartyWidgetObsSizing
            .For(stage, new Dictionary<string, object> { ["scale"] = 200 })
            .Should()
            .Be(stage.ObsSetup);
    }
}
