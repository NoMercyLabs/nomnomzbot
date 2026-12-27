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
using NomNomzBot.Application.AdScheduler;
using NomNomzBot.Domain.Stream.AdScheduler;

namespace NomNomzBot.Infrastructure.Stream.AdBreak;

/// <summary>
/// In-memory chat rate and latest big moments per channel. It keeps the last hour of chat: the last 3 minutes give
/// the rate the scheduler acts on, and the hour gives the average to compare with.
/// </summary>
public sealed class ChannelActivitySignal : IChannelActivitySignal
{
    private static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan BaselineWindow = TimeSpan.FromMinutes(60);

    private readonly ConcurrentDictionary<Guid, ChannelBuffer> _channels = new();

    public void RecordChat(Guid broadcasterId, string userId, DateTimeOffset at) =>
        Buffer(broadcasterId).AddChat(userId, at);

    public void RecordEvent(Guid broadcasterId, AdHoldOffKind kind, DateTimeOffset at) =>
        Buffer(broadcasterId).AddEvent(kind, at);

    public void RecordNextAd(Guid broadcasterId, DateTimeOffset? nextAdAt) =>
        Buffer(broadcasterId).SetNextAd(nextAdAt);

    public ChannelActivitySnapshot GetSnapshot(Guid broadcasterId, DateTimeOffset now) =>
        _channels.TryGetValue(broadcasterId, out ChannelBuffer? buffer) switch
        {
            true => buffer!.Snapshot(now),
            false => new(0, 0, 0, new Dictionary<AdHoldOffKind, DateTimeOffset>(), null),
        };

    private ChannelBuffer Buffer(Guid broadcasterId) =>
        _channels.GetOrAdd(broadcasterId, _ => new());

    private sealed class ChannelBuffer
    {
        private readonly Lock _gate = new();
        private readonly Queue<(DateTimeOffset At, string UserId)> _chat = new();
        private readonly Dictionary<AdHoldOffKind, DateTimeOffset> _events = [];
        private DateTimeOffset? _nextAdAt;

        public void AddChat(string userId, DateTimeOffset at)
        {
            lock (_gate)
            {
                _chat.Enqueue((at, userId));
                while (_chat.Count > 0 && _chat.Peek().At < at - BaselineWindow)
                    _chat.Dequeue();
            }
        }

        public void AddEvent(AdHoldOffKind kind, DateTimeOffset at)
        {
            lock (_gate)
            {
                if (!_events.TryGetValue(kind, out DateTimeOffset known) || at > known)
                    _events[kind] = at;
            }
        }

        public void SetNextAd(DateTimeOffset? nextAdAt)
        {
            lock (_gate)
                _nextAdAt = nextAdAt;
        }

        public ChannelActivitySnapshot Snapshot(DateTimeOffset now)
        {
            lock (_gate)
            {
                int recent = 0;
                int inHour = 0;
                HashSet<string> chatters = [];
                foreach ((DateTimeOffset at, string userId) in _chat)
                {
                    if (at < now - BaselineWindow || at > now)
                        continue;

                    inHour++;
                    if (at < now - RateWindow)
                        continue;

                    recent++;
                    chatters.Add(userId);
                }

                return new(
                    recent / RateWindow.TotalMinutes,
                    chatters.Count,
                    inHour / BaselineWindow.TotalMinutes,
                    new Dictionary<AdHoldOffKind, DateTimeOffset>(_events),
                    // A time that has passed is not a next ad: that ad ran, or its stream ended.
                    (_nextAdAt > now) switch
                    {
                        true => _nextAdAt,
                        false => null,
                    }
                );
            }
        }
    }
}
