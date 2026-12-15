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
using NomNomzBot.Infrastructure.Music;

namespace NomNomzBot.Infrastructure.Tests.Music;

public class SongRequestRangeTests
{
    [Fact]
    public void Split_MinutesRange_PeelsTokenOffLink()
    {
        (string rest, TimeSpan? start, TimeSpan? end) = SongRequestRange.Split(
            "https://youtu.be/abc 1:20-3:05"
        );

        rest.Should().Be("https://youtu.be/abc");
        start.Should().Be(TimeSpan.FromSeconds(80));
        end.Should().Be(TimeSpan.FromSeconds(185));
    }

    [Fact]
    public void Split_HoursRange_ParsesHoursMinutesSeconds()
    {
        (string rest, TimeSpan? start, TimeSpan? end) = SongRequestRange.Split(
            "some song 1:00:10-1:02:00"
        );

        rest.Should().Be("some song");
        start.Should().Be(new TimeSpan(1, 0, 10));
        end.Should().Be(new TimeSpan(1, 2, 0));
    }

    [Fact]
    public void Split_OpenEnd_LeavesEndNull()
    {
        (string rest, TimeSpan? start, TimeSpan? end) = SongRequestRange.Split("link 1:20-");

        rest.Should().Be("link");
        start.Should().Be(TimeSpan.FromSeconds(80));
        end.Should().BeNull();
    }

    [Fact]
    public void Split_PlainSeconds_ParsesBothBounds()
    {
        (string rest, TimeSpan? start, TimeSpan? end) = SongRequestRange.Split(
            "https://youtu.be/abc 80-200"
        );

        rest.Should().Be("https://youtu.be/abc");
        start.Should().Be(TimeSpan.FromSeconds(80));
        end.Should().Be(TimeSpan.FromSeconds(200));
    }

    [Theory]
    [InlineData("Greatest Hits 2000-2010")]
    [InlineData("some song 1-2")]
    [InlineData("song 99999999999999999999999-")]
    [InlineData("https://youtu.be/abc 99999999999999999999999-")]
    [InlineData("https://youtu.be/abc 1:20-123456")]
    [InlineData("https://youtu.be/abc 1:99-")]
    [InlineData("https://youtu.be/abc 1:20-3:60")]
    [InlineData("https://youtu.be/abc 1:60:00-")]
    public void Split_TitleYearsOverflowOrBadMinutesAndSeconds_KeepTheWholeArgument(string argument)
    {
        (string rest, TimeSpan? start, TimeSpan? end) = SongRequestRange.Split(argument);

        rest.Should().Be(argument);
        start.Should().BeNull();
        end.Should().BeNull();
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=abc&t=80")]
    [InlineData("https://youtu.be/abc?t=80")]
    [InlineData("just a title")]
    [InlineData("80-200")]
    [InlineData("link 1:20")]
    public void Split_NoRange_ReturnsArgumentUnchanged(string argument)
    {
        (string rest, TimeSpan? start, TimeSpan? end) = SongRequestRange.Split(argument);

        rest.Should().Be(argument);
        start.Should().BeNull();
        end.Should().BeNull();
    }

    [Fact]
    public void Clamp_RangeInsideCap_ReturnsRangeLength()
    {
        TimeSpan? length = SongRequestRange.Clamp(
            TimeSpan.FromSeconds(80),
            TimeSpan.FromSeconds(185),
            TimeSpan.FromMinutes(5),
            TimeSpan.FromMinutes(10)
        );

        length.Should().Be(TimeSpan.FromSeconds(105));
    }

    [Fact]
    public void Clamp_RangeLongerThanCap_ReturnsCap()
    {
        TimeSpan? length = SongRequestRange.Clamp(
            TimeSpan.Zero,
            TimeSpan.FromMinutes(4),
            TimeSpan.FromMinutes(5),
            TimeSpan.FromMinutes(2)
        );

        length.Should().Be(TimeSpan.FromMinutes(2));
    }

    [Fact]
    public void Clamp_OpenEnd_RunsToTrackEnd()
    {
        TimeSpan? length = SongRequestRange.Clamp(
            TimeSpan.FromSeconds(100),
            null,
            TimeSpan.FromSeconds(180),
            TimeSpan.FromMinutes(10)
        );

        length.Should().Be(TimeSpan.FromSeconds(80));
    }

    [Fact]
    public void Clamp_EndPastTrack_StopsAtTrackLength()
    {
        TimeSpan? length = SongRequestRange.Clamp(
            TimeSpan.FromSeconds(100),
            TimeSpan.FromSeconds(500),
            TimeSpan.FromSeconds(180),
            TimeSpan.FromMinutes(10)
        );

        length.Should().Be(TimeSpan.FromSeconds(80));
    }

    [Theory]
    [InlineData(100, 100)]
    [InlineData(120, 100)]
    [InlineData(200, null)]
    public void Clamp_EmptyOrBackwardsRange_ReturnsNull(int startSeconds, int? endSeconds)
    {
        TimeSpan? length = SongRequestRange.Clamp(
            TimeSpan.FromSeconds(startSeconds),
            endSeconds is { } e ? TimeSpan.FromSeconds(e) : null,
            TimeSpan.FromSeconds(180),
            TimeSpan.FromMinutes(10)
        );

        length.Should().BeNull();
    }
}
