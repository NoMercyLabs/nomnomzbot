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
/// The served SDK tells the bot which speech lines it really played. Points are given back by these reports, so
/// a line counts as heard from the moment it plays, and a clear names only the lines that never started.
/// </summary>
public sealed class OverlaySdkHeardLinesTests
{
    private static void Line(OverlaySdkRuntime page, int lineId) =>
        page.Deliver(
            "TtsSpeak",
            new
            {
                text = "line",
                audioUrl = $"https://x/{lineId}.mp3",
                lineId,
            }
        );

    [Fact]
    public void A_clear_reports_the_waiting_lines_and_not_the_one_that_was_playing()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Joined();
        Line(page, 7);
        Line(page, 8);
        Line(page, 9);

        page.Deliver("TtsQueueControl", new { action = "clear", clearId = "clear-1" });

        page.SentFrames.Should()
            .Contain("\"target\":\"ReportTtsLineStarted\",\"arguments\":[\"widget-1\",7]");
        page.SentFrames.Should().NotContain("[\"widget-1\",8]");
        page.SentFrames.Should()
            .Contain(
                "\"target\":\"ReportTtsQueueCleared\",\"arguments\":[\"widget-1\",\"clear-1\",[8,9]]"
            );
    }

    [Fact]
    public void A_line_the_bot_refunded_already_stops_and_the_next_one_plays()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Joined();
        Line(page, 7);
        Line(page, 8);

        page.Complete("action-1", false);

        page.Text("__elements[0].playing").Should().Be("false");
        page.Text("__elements[1].playing").Should().Be("true");
    }
}
