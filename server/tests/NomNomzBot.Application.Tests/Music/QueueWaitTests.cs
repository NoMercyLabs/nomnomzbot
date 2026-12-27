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
using NomNomzBot.Application.Music.Services;

namespace NomNomzBot.Application.Tests.Music;

/// <summary>
/// Proves the one queue-wait estimate: the playing track adds only its remainder, every track ahead adds its length.
/// </summary>
public class QueueWaitTests
{
    private static NowPlaying Current(int durationMs, int progressMs, bool isPlaying) =>
        new("Now", "Artist", null, null, durationMs, progressMs, isPlaying, 50, null, "spotify");

    private static MusicQueueItem Item(int durationMs) =>
        new("Track", "Artist", null, durationMs, "viewer");

    [Fact]
    public void Before_EmptyQueue_WaitsForTheRemainderOfTheCurrentTrack()
    {
        MusicQueue queue = new(Current(180_000, 90_000, true), []);

        QueueWait.Before(queue, 0).Should().Be(TimeSpan.FromSeconds(90));
    }

    [Fact]
    public void Before_AddsOnlyTheTracksAheadOfThePosition()
    {
        MusicQueue queue = new(
            Current(180_000, 120_000, true),
            [Item(120_000), Item(30_000), Item(500_000)]
        );

        QueueWait.Before(queue, 2).Should().Be(TimeSpan.FromSeconds(60 + 120 + 30));
    }

    [Fact]
    public void Before_ProgressPastTheDuration_CountsAsZero()
    {
        MusicQueue queue = new(Current(100_000, 105_000, true), [Item(120_000)]);

        QueueWait.Before(queue, 1).Should().Be(TimeSpan.FromMinutes(2));
    }

    [Fact]
    public void Before_PausedCurrentTrack_AddsNothing()
    {
        MusicQueue queue = new(Current(180_000, 10_000, false), [Item(60_000)]);

        QueueWait.Before(queue, 1).Should().Be(TimeSpan.FromMinutes(1));
    }

    [Theory]
    [InlineData(0, "0:00")]
    [InlineData(59, "0:59")]
    [InlineData(239, "3:59")]
    [InlineData(4500, "75:00")]
    public void Format_GivesMinutesAndSecondsWithoutAnHourCap(int seconds, string expected)
    {
        QueueWait.Format(TimeSpan.FromSeconds(seconds)).Should().Be(expected);
    }
}
