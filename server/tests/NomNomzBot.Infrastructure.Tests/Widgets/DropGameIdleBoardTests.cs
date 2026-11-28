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

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// The drop game draws no on-stream leaderboard in any phase (the permanent scores and the public scoreboard
/// stay elsewhere), and an idle lobby draws nothing. A SOURCE-TEXT guard: the widget is browser code.
/// </summary>
public sealed class DropGameIdleBoardTests
{
    private static string Source() => File.ReadAllText(WidgetAssetPaths.VueFile("drop_game"));

    [Fact]
    public void A_frame_without_a_usable_spawnX_still_travels_sideways()
    {
        string source = Source();

        source.Should().Contain("Number.isFinite(f.spawnX)");
        source.Should().Contain("f.landingX + (f.landingX > 50 ? -25 : 25)");
    }

    [Fact]
    public void The_widget_carries_no_how_to_play_hint()
    {
        Source().Should().NotContain("Type !drop to play");
    }

    [Fact]
    public void The_widget_draws_no_leaderboard_in_any_phase_and_ignores_a_saved_boardAnchor()
    {
        string source = Source();

        source.Should().NotContain("boardRows");
        source.Should().NotContain("boardTitle");
        source.Should().NotContain("boardAnchor", "a saved boardAnchor value is never read");
        source.Should().NotContain("class=\"nnz-card nnz-placed board\"");
        source.Should().NotContain("Nailed it.");
        source.Should().NotContain("Nobody hit it.");
    }

    [Fact]
    public void A_missing_game_type_is_PixelPlush_and_a_switch_waits_for_the_round_to_end()
    {
        string source = Source();

        source
            .Should()
            .Contain(
                "s.gameType === 'seedlingdrop' ? 'seedlingdrop' : 'parachute'",
                "missing means parachute"
            );
        source.Should().Contain("function applyType(pinned?: GameType)");
        source
            .Should()
            .Contain(
                "applyType(d.gameType === 'seedlingdrop' || d.gameType === 'parachute' ? d.gameType : undefined)",
                "the type the server pinned in the round_open frame wins over the saved setting"
            );
        source.Should().Contain("if (roundOpen) return", "a round keeps the type it opened with");
        source.Should().Contain("seedlingdrop_pack_id", "each type reads its own settings");
    }

    [Fact]
    public void The_stage_draws_nothing_until_a_drop_is_in_the_air()
    {
        Source()
            .Should()
            .MatchRegex(
                @"<div\s+v-if=""flights\.length""\s+class=""stage""",
                "a lobby with no drops shows nothing on screen"
            );
    }
}
