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
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _busyUntil = new();

    public int Enqueue(Guid broadcasterId, int durationMs)
    {
        DateTimeOffset now = time.GetUtcNow();
        TimeSpan length = TimeSpan.FromMilliseconds(Math.Max(0, durationMs));
        DateTimeOffset end = _busyUntil.AddOrUpdate(
            broadcasterId,
            now + length,
            (_, busy) => Later(busy, now) + length
        );
        return MillisecondsUntil(end, now);
    }

    public int RemainingMs(Guid broadcasterId)
    {
        if (!_busyUntil.TryGetValue(broadcasterId, out DateTimeOffset busy))
            return 0;
        return MillisecondsUntil(busy, time.GetUtcNow());
    }

    public void Clear(Guid broadcasterId) => _busyUntil.TryRemove(broadcasterId, out _);

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private static int MillisecondsUntil(DateTimeOffset end, DateTimeOffset now) =>
        (int)Math.Max(0, (end - now).TotalMilliseconds);
}
