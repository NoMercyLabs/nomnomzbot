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

using System.Collections.Concurrent;
using NomNomzBot.Application.Sound.Services;

namespace NomNomzBot.Infrastructure.Sound;

/// <summary>Tracks, per channel, when the overlay audio lane will be free. Singleton.</summary>
public sealed class OverlayAudioLane(TimeProvider time) : IOverlayAudioLane
{
    private readonly ConcurrentDictionary<Guid, ChannelLane> _lanes = new();

    public int Enqueue(Guid broadcasterId, int durationMs)
    {
        ChannelLane lane = LaneOf(broadcasterId);
        lock (lane)
        {
            DateTimeOffset now = time.GetUtcNow();
            lane.BusyUntil = Later(lane.BusyUntil, now) + Length(durationMs);
            return MillisecondsUntil(lane.BusyUntil, now);
        }
    }

    public void EnqueueClip(Guid broadcasterId, int durationMs)
    {
        ChannelLane lane = LaneOf(broadcasterId);
        lock (lane)
        {
            DateTimeOffset now = time.GetUtcNow();
            TimeSpan length = Length(durationMs);
            lane.Clips.RemoveAll(clip => clip.End <= now);

            int playing = lane.Clips.FindIndex(clip => clip.Start <= now);
            if (playing < 0)
            {
                DateTimeOffset start = Later(lane.BusyUntil, now);
                lane.BusyUntil = start + length;
                lane.Clips.Add(new ClipSlot(start, start + length));
                lane.ClipEnd = start + length;
                return;
            }

            // The overlay stops the playing clip, so what waits behind it moves by the difference.
            ClipSlot stopped = lane.Clips[playing];
            TimeSpan shift = length - (stopped.End - now);
            lane.Clips.RemoveAt(playing);
            for (int index = 0; index < lane.Clips.Count; index++)
            {
                ClipSlot queued = lane.Clips[index];
                if (queued.Start >= stopped.End)
                    lane.Clips[index] = new ClipSlot(queued.Start + shift, queued.End + shift);
            }

            lane.BusyUntil += shift;
            lane.Clips.Add(new ClipSlot(now, now + length));
            lane.ClipEnd = now + length;
        }
    }

    public int RemainingMs(Guid broadcasterId)
    {
        ChannelLane lane = LaneOf(broadcasterId);
        lock (lane)
            return MillisecondsUntil(lane.BusyUntil, time.GetUtcNow());
    }

    public void Clear(Guid broadcasterId) => _lanes.TryRemove(broadcasterId, out _);

    public int ClipRemainingMs(Guid broadcasterId)
    {
        ChannelLane lane = LaneOf(broadcasterId);
        lock (lane)
            return MillisecondsUntil(lane.ClipEnd, time.GetUtcNow());
    }

    private ChannelLane LaneOf(Guid broadcasterId) =>
        _lanes.GetOrAdd(broadcasterId, _ => new ChannelLane());

    private static TimeSpan Length(int durationMs) =>
        TimeSpan.FromMilliseconds(Math.Max(0, durationMs));

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static int MillisecondsUntil(DateTimeOffset end, DateTimeOffset now) =>
        (int)Math.Max(0, (end - now).TotalMilliseconds);

    private readonly record struct ClipSlot(DateTimeOffset Start, DateTimeOffset End);

    private sealed class ChannelLane
    {
        public DateTimeOffset BusyUntil { get; set; }

        public DateTimeOffset ClipEnd { get; set; }

        public List<ClipSlot> Clips { get; } = [];
    }
}
