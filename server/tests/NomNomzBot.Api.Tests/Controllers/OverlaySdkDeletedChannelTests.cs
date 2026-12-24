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
/// An overlay page that is open while its channel is deleted goes blank, and loads again by itself at the same
/// address once the channel is back. Runs the served SDK, so it proves what the page does, not its text.
/// </summary>
public sealed class OverlaySdkDeletedChannelTests
{
    /// <summary>A page that shows something, a timer the test can fire, and a bot that refuses its address.</summary>
    private const string RefusedPage = """
        var __reloads = 0;
        location.reload = function () { __reloads++; };
        var __later = null;
        setTimeout = function (run) { __later = run; return 0; };
        document.body.style = {};
        document.body.innerHTML = "<p>alerts</p>";
        var __accept = fetch;
        fetch = function () { return Promise.resolve({ status: 403, ok: false }); };
        """;

    [Fact]
    public void An_open_page_goes_blank_when_its_address_is_refused()
    {
        OverlaySdkRuntime page = RefusedAfterDrop();

        page.Text("document.body.innerHTML").Should().BeEmpty();
        page.Text("document.body.style.display").Should().Be("none");
        page.Text("__reloads").Should().Be("0");
    }

    [Fact]
    public void A_blank_page_loads_again_when_its_address_works_again()
    {
        OverlaySdkRuntime page = RefusedAfterDrop();

        page.Evaluate("fetch = __accept; __later()");

        page.Text("__reloads").Should().Be("1");
    }

    [Fact]
    public void A_page_that_only_lost_its_connection_keeps_what_it_shows()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Joined();
        page.Evaluate(RefusedPage);
        page.Evaluate("fetch = function () { return Promise.reject(new Error('offline')); }");

        page.Evaluate("__sockets[0].onclose()");
        page.Evaluate("__later()");
        page.Evaluate("fetch = __accept; __later()");

        page.Text("document.body.innerHTML").Should().Be("<p>alerts</p>");
        page.Text("__reloads").Should().Be("0");
    }

    private static OverlaySdkRuntime RefusedAfterDrop()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Joined();
        page.Evaluate(RefusedPage);
        page.Evaluate("__sockets[0].onclose()");
        page.Evaluate("__later()");
        return page;
    }
}
