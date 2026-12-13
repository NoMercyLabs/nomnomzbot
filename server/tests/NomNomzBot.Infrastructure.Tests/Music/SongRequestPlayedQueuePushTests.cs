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
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Tests.Identity;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Music;

/// <summary>
/// Live 2026-12-12: the overlay "Up Next" list kept a song that had already played, because the director
/// removed the row and only announced the play. The push after the play carries the queue without it.
/// </summary>
public sealed class SongRequestPlayedQueuePushTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-00000000cc03");

    [Fact]
    public async Task A_played_request_pushes_the_queue_without_that_song()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .SnapshotQueue(Channel.ToString())
            .Returns([new SongRequestQueueSnapshotItem("Second Song", "viewer2", 180, 1, "BB22")]);
        RecordingEventBus bus = new();
        SongRequestPlayedQueuePush sut = new(music, bus);

        await sut.HandleAsync(
            new SongRequestPlayedEvent
            {
                BroadcasterId = Channel,
                ItemId = "AA11",
                TrackUri = "spotify:track:first",
            }
        );

        SongRequestQueueChangedEvent pushed = bus
            .Published.Should()
            .ContainSingle()
            .Subject.Should()
            .BeOfType<SongRequestQueueChangedEvent>()
            .Subject;
        pushed.BroadcasterId.Should().Be(Channel);
        pushed.Items.Select(i => i.Title).Should().Equal("Second Song");
        pushed.Items.Select(i => i.Code).Should().NotContain("AA11");
    }

    [Fact]
    public async Task A_dropped_request_pushes_the_queue_without_that_song()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music
            .SnapshotQueue(Channel.ToString())
            .Returns([new SongRequestQueueSnapshotItem("Second Song", "viewer2", 180, 1, "BB22")]);
        RecordingEventBus bus = new();
        SongRequestPlayedQueuePush sut = new(music, bus);

        await sut.HandleAsync(
            new SongRequestDroppedEvent
            {
                BroadcasterId = Channel,
                ItemId = "AA11",
                TrackUri = "spotify:track:first",
            }
        );

        SongRequestQueueChangedEvent pushed = bus
            .Published.Should()
            .ContainSingle()
            .Subject.Should()
            .BeOfType<SongRequestQueueChangedEvent>()
            .Subject;
        pushed.BroadcasterId.Should().Be(Channel);
        pushed.Items.Select(i => i.Code).Should().Equal("BB22");
    }

    [Fact]
    public async Task A_played_request_with_nothing_left_pushes_an_empty_queue()
    {
        IMusicService music = Substitute.For<IMusicService>();
        music.SnapshotQueue(Channel.ToString()).Returns([]);
        RecordingEventBus bus = new();
        SongRequestPlayedQueuePush sut = new(music, bus);

        await sut.HandleAsync(
            new SongRequestPlayedEvent
            {
                BroadcasterId = Channel,
                ItemId = "AA11",
                TrackUri = "spotify:track:first",
            }
        );

        bus.Published.Should()
            .ContainSingle()
            .Which.Should()
            .BeOfType<SongRequestQueueChangedEvent>()
            .Which.Items.Should()
            .BeEmpty();
    }
}
