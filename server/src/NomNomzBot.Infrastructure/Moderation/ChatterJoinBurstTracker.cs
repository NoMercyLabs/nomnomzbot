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
using NomNomzBot.Domain.Moderation.SpamDefense;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Keeps each channel's own chatter-joins-per-minute baseline and says when the current minute is a
/// join burst (spam-defense.md §L3). A join is a chatter's first message in the channel. The burst only
/// raises how closely the window is judged; it never selects an account.
///
/// <para>A burst minute is not recorded into the baseline, so a long wave cannot teach the channel that
/// waves are normal. Quiet minutes between joins are recorded as zero, so the baseline is a true rate.</para>
/// </summary>
public sealed class ChatterJoinBurstTracker
{
    private readonly ConcurrentDictionary<Guid, ChannelState> _channels = new();

    /// <summary>Record one join and say whether the minute it landed in is a burst.</summary>
    public bool Observe(Guid broadcasterId, string userId, DateTimeOffset at, double burstFactor)
    {
        ChannelState state = _channels.GetOrAdd(broadcasterId, _ => new ChannelState());
        lock (state)
            return state.Observe(userId, at, burstFactor);
    }

    /// <summary>Whether the minute of <paramref name="at"/> is already a burst, without counting a join.</summary>
    public bool IsBurst(Guid broadcasterId, DateTimeOffset at)
    {
        if (!_channels.TryGetValue(broadcasterId, out ChannelState? state))
            return false;

        lock (state)
            return state.IsBurst(at);
    }

    /// <summary>
    /// True once per burst minute: the first caller raises the alarm, so a wave of hundreds starts or
    /// extends one lockdown a minute instead of one per chatter.
    /// </summary>
    public bool TryClaimAlarm(Guid broadcasterId, DateTimeOffset at)
    {
        if (!_channels.TryGetValue(broadcasterId, out ChannelState? state))
            return false;

        lock (state)
            return state.TryClaimAlarm(at);
    }

    private sealed class ChannelState
    {
        private readonly ChannelBaseline _baseline = new();
        private readonly HashSet<string> _minute = [];
        private DateTimeOffset _minuteStart = DateTimeOffset.MinValue;
        private bool _burst;
        private bool _alarmClaimed;

        private static DateTimeOffset MinuteOf(DateTimeOffset at) =>
            new(at.Year, at.Month, at.Day, at.Hour, at.Minute, 0, TimeSpan.Zero);

        public bool IsBurst(DateTimeOffset at) => _burst && MinuteOf(at) == _minuteStart;

        public bool TryClaimAlarm(DateTimeOffset at)
        {
            if (_alarmClaimed || !IsBurst(at))
                return false;

            _alarmClaimed = true;
            return true;
        }

        public bool Observe(string userId, DateTimeOffset at, double burstFactor)
        {
            DateTimeOffset minute = MinuteOf(at);
            if (minute > _minuteStart)
                CloseMinute(minute);

            _minute.Add(userId);
            _burst =
                _burst
                || (
                    _baseline.HasEnoughHistory
                    && LockdownWindow.IsJoinBurst(_minute.Count, _baseline.Mean, burstFactor)
                );
            return _burst;
        }

        private void CloseMinute(DateTimeOffset next)
        {
            if (_minuteStart != DateTimeOffset.MinValue)
            {
                if (!_burst)
                    _baseline.Record(_minute.Count);

                int quiet = (int)Math.Min(60, (next - _minuteStart).TotalMinutes - 1);
                for (int i = 0; i < quiet; i++)
                    _baseline.Record(0);
            }

            _minute.Clear();
            _burst = false;
            _alarmClaimed = false;
            _minuteStart = next;
        }
    }
}
