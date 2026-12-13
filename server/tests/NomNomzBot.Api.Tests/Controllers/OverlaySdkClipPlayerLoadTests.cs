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

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// <c>NomNomz.loadClipPlayer</c>, run for real: the served SDK executes in Jint. Proves the one loader the clip
/// widgets share adds the bot's player script once, gives what the script defined, and tries again after a failure.
/// </summary>
public sealed class OverlaySdkClipPlayerLoadTests
{
    private const string Start = """
        var __result = "pending";
        var __loads = 0;
        function __load() {
          __loads++;
          NomNomz.loadClipPlayer().then(
            function (player) { __result = "ok:" + player.name; },
            function (error) { __result = "failed:" + error.message; }
          );
        }
        """;

    private static OverlaySdkRuntime Page()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Joined();
        page.Evaluate(Start);
        return page;
    }

    [Fact]
    public void It_adds_the_bot_player_script_and_gives_what_the_script_defined()
    {
        OverlaySdkRuntime page = Page();

        page.Evaluate("__load()");

        page.Text("__elements[__elements.length - 1].src").Should().Be("/vendor/nomercy-player.js");
        page.Evaluate(
            "window.NomNomzPlayer = { name: 'player' }; __elements[__elements.length - 1].onload()"
        );
        page.Text("__result").Should().Be("ok:player");
    }

    [Fact]
    public void It_adds_the_script_once_for_two_callers()
    {
        OverlaySdkRuntime page = Page();
        int before = int.Parse(page.Text("__elements.length"));

        page.Evaluate("__load(); __load()");

        int.Parse(page.Text("__elements.length")).Should().Be(before + 1);
    }

    [Fact]
    public void A_script_that_does_not_load_rejects_and_the_next_call_tries_again()
    {
        OverlaySdkRuntime page = Page();
        page.Evaluate("__load()");
        page.Evaluate("__elements[__elements.length - 1].onerror()");
        page.Text("__result").Should().Be("failed:The clip player script did not load");
        int afterFailure = int.Parse(page.Text("__elements.length"));

        page.Evaluate("__load()");

        int.Parse(page.Text("__elements.length")).Should().Be(afterFailure + 1);
    }

    [Fact]
    public void A_script_that_defines_no_player_rejects()
    {
        OverlaySdkRuntime page = Page();
        page.Evaluate("__load(); __elements[__elements.length - 1].onload()");

        page.Text("__result")
            .Should()
            .Be("failed:The clip player script did not define the player");
    }
}
