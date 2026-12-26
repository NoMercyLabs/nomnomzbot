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

// Stoney, 2026-12-04: "deleting a message that triggered a tts did not stop the tts playback, this is a user
// safety issue". The server pushed the retraction to the overlay group, but the audio page never read it.
public sealed class OverlaySdkTtsRetractTests
{
    private static void Line(OverlaySdkRuntime page, string name, string author = "viewer") =>
        page.Deliver(
            "TtsSpeak",
            new
            {
                text = name,
                audioUrl = $"https://x/{name}.mp3",
                sourceMessageId = $"msg-{name}",
                authorUserId = author,
            }
        );

    private static void Retract(OverlaySdkRuntime page, string? messageId, string? author) =>
        page.Deliver(
            "Retract",
            new
            {
                sourceMessageId = messageId,
                authorUserId = author,
                reason = messageId is null ? "user_ban" : "message_deleted",
            }
        );

    private static string Playing(OverlaySdkRuntime page, int element) =>
        page.Text($"__elements[{element}].playing");

    [Fact]
    public void Deleting_the_message_of_the_line_that_plays_stops_it_and_the_next_line_starts()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Connected();

        Line(page, "bad");
        Line(page, "good", author: "other");
        Retract(page, "msg-bad", "viewer");

        Playing(page, 0).Should().Be("false", "its message was deleted");
        Playing(page, 1).Should().Be("true");
    }

    [Fact]
    public void Deleting_the_message_of_a_waiting_line_drops_it_and_the_playing_line_goes_on()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Connected();

        Line(page, "first", author: "other");
        Line(page, "bad");
        Line(page, "last", author: "other");
        Retract(page, "msg-bad", "viewer");

        Playing(page, 0).Should().Be("true");
        page.Evaluate("__elements[0].fire('ended')");

        Playing(page, 1).Should().Be("false", "the deleted line never plays");
        Playing(page, 2).Should().Be("true");
    }

    [Fact]
    public void A_ban_or_timeout_drops_every_line_of_that_viewer()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Connected();

        Line(page, "one");
        Line(page, "two");
        Line(page, "kept", author: "other");
        Retract(page, null, "viewer");

        Playing(page, 0).Should().Be("false");
        Playing(page, 1).Should().Be("false");
        Playing(page, 2).Should().Be("true");
    }

    [Theory]
    [InlineData("kick", "true")] // the Kick person with the same id is someone else
    [InlineData("twitch", "false")]
    [InlineData(null, "false")] // no platform means Twitch
    public void A_ban_stops_only_the_person_of_that_platform(string? platform, string playing)
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Connected();

        Line(page, "twitch-line", author: "222");
        page.Deliver(
            "Retract",
            new
            {
                authorUserId = "222",
                authorPlatform = platform,
                reason = "user_ban",
            }
        );

        Playing(page, 0).Should().Be(playing);
    }

    [Fact]
    public void A_line_from_another_message_keeps_playing()
    {
        OverlaySdkRuntime page = OverlaySdkRuntime.Connected();

        Line(page, "fine");
        Retract(page, "msg-other", "someone");

        Playing(page, 0).Should().Be("true");
    }
}
