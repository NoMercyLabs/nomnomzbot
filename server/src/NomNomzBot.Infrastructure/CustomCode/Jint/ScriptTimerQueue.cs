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

using Jint;
using Jint.Native;

namespace NomNomzBot.Infrastructure.CustomCode.Jint;

/// <summary>
/// The timers one script run scheduled with <c>setTimeout</c> and <c>setInterval</c>. Jint runs the main code in one
/// call, so the executor drains this queue afterwards: the earliest timer first (ties in the order they were set),
/// waiting for each on the run's own clock, so a timer can never outlive the run's time budget.
/// </summary>
internal sealed class ScriptTimerQueue(TimeProvider clock)
{
    // An interval of 0 would spin the run until its budget; the browser floor of a few ms keeps it a timer.
    private const double MinIntervalMs = 4;

    private sealed class PendingTimer(
        int id,
        JsValue callback,
        JsValue[] args,
        double intervalMs,
        bool repeats
    )
    {
        public int Id { get; } = id;
        public JsValue Callback { get; } = callback;
        public JsValue[] Args { get; } = args;
        public double IntervalMs { get; } = intervalMs;
        public bool Repeats { get; } = repeats;
        public DateTimeOffset Due { get; set; }
        public long Order { get; set; }
    }

    private readonly Dictionary<int, PendingTimer> _pending = [];
    private int _nextId;
    private long _nextOrder;

    /// <summary>True while an interval is still set: the likely reason a run ran out of time.</summary>
    public bool HasInterval => _pending.Values.Any(t => t.Repeats);

    public int Add(JsValue callback, double delayMs, bool repeats, JsValue args)
    {
        double interval = repeats ? Math.Max(MinIntervalMs, delayMs) : Math.Max(0, delayMs);
        JsValue[] values = args is JsArray array ? [.. array] : [];
        PendingTimer timer = new(++_nextId, callback, values, interval, repeats);
        Schedule(timer);
        _pending[timer.Id] = timer;
        return timer.Id;
    }

    public void Clear(double id) => _pending.Remove((int)id);

    /// <summary>
    /// Runs every pending timer until none is left. <paramref name="wait"/> holds the run until a timer is due and
    /// throws when the run's budget ends, which ends the drain with the run's usual time-out outcome.
    /// </summary>
    public void Drain(Engine engine, Action<TimeSpan> wait)
    {
        engine.Advanced.ProcessTasks();
        while (_pending.Count > 0)
        {
            PendingTimer next = _pending.Values.OrderBy(t => t.Due).ThenBy(t => t.Order).First();
            TimeSpan until = next.Due - clock.GetUtcNow();
            if (until > TimeSpan.Zero)
                wait(until);

            if (next.Repeats)
                Schedule(next);
            else
                _pending.Remove(next.Id);

            engine.Invoke(next.Callback, next.Args);
            engine.Advanced.ProcessTasks();
        }
    }

    private void Schedule(PendingTimer timer)
    {
        timer.Due = clock.GetUtcNow().AddMilliseconds(timer.IntervalMs);
        timer.Order = ++_nextOrder;
    }
}
