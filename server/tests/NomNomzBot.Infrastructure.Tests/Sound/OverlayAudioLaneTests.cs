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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Infrastructure.Sound;

namespace NomNomzBot.Infrastructure.Tests.Sound;

/// <summary>
/// Live 2026-12-10: a raid sound followed by a TTS line resumed the music while the line still spoke,
/// because the duck timed only the line's own length. The lane times the end of everything queued.
/// </summary>
public sealed class OverlayAudioLaneTests
{
    private static readonly Guid Channel = Guid.NewGuid();

    [Fact]
    public void A_line_queued_behind_a_sound_ends_after_both()
    {
        FakeTimeProvider clock = new();
        OverlayAudioLane lane = new(clock);

        lane.Enqueue(Channel, 3000).Should().Be(3000);
        lane.Enqueue(Channel, 2000).Should().Be(5000);
        lane.RemainingMs(Channel).Should().Be(5000);
    }

    [Fact]
    public void The_lane_counts_down_and_a_free_lane_starts_from_now()
    {
        FakeTimeProvider clock = new();
        OverlayAudioLane lane = new(clock);
        lane.Enqueue(Channel, 3000);

        clock.Advance(TimeSpan.FromMilliseconds(1000));
        lane.RemainingMs(Channel).Should().Be(2000);

        clock.Advance(TimeSpan.FromMilliseconds(5000));
        lane.RemainingMs(Channel).Should().Be(0);
        lane.Enqueue(Channel, 1500).Should().Be(1500);
    }

    [Fact]
    public void A_clip_that_replaces_the_playing_clip_is_waited_for_alone()
    {
        FakeTimeProvider clock = new();
        OverlayAudioLane lane = new(clock);
        lane.EnqueueClip(Channel, 8000);
        clock.Advance(TimeSpan.FromMilliseconds(1000));

        lane.EnqueueClip(Channel, 2000);

        lane.ClipRemainingMs(Channel).Should().Be(2000);
        lane.RemainingMs(Channel).Should().Be(2000);
    }

    [Fact]
    public void Each_channel_has_its_own_lane()
    {
        FakeTimeProvider clock = new();
        OverlayAudioLane lane = new(clock);
        lane.Enqueue(Channel, 4000);

        lane.RemainingMs(Guid.NewGuid()).Should().Be(0);
        lane.Enqueue(Guid.NewGuid(), 1000).Should().Be(1000);
    }
}
