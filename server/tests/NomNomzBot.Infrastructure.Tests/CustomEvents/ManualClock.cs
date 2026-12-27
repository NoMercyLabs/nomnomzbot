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

namespace NomNomzBot.Infrastructure.Tests.CustomEvents;

/// <summary>
/// A clock whose waits end only when the test says so. A pending wait of a known length also tells the test that the
/// code under test reached that wait, with everything before it done.
/// </summary>
internal sealed class ManualClock : TimeProvider
{
    private readonly List<Wait> _waits = [];
    private TaskCompletionSource _nextWait = NewSignal();

    /// <summary>What the runner logged, told when a wait runs out.</summary>
    public Func<string> RunnerLog { get; init; } = () => "";

    public override ITimer CreateTimer(
        TimerCallback callback,
        object? state,
        TimeSpan dueTime,
        TimeSpan period
    )
    {
        Wait wait = new(this, dueTime, () => callback(state));
        lock (_waits)
        {
            _waits.Add(wait);
            _nextWait.SetResult();
            _nextWait = NewSignal();
        }
        return wait;
    }

    /// <summary>Returns once the code under test waits for <paramref name="length"/>.</summary>
    public async Task PendingAsync(TimeSpan length) => await FindAsync(length);

    public async Task ElapseAsync(TimeSpan length)
    {
        Wait wait = await FindAsync(length);
        wait.Dispose();
        wait.Fire();
    }

    private async Task<Wait> FindAsync(TimeSpan length)
    {
        while (true)
        {
            Task nextWait;
            lock (_waits)
            {
                if (_waits.Find(wait => wait.Length == length) is { } found)
                    return found;
                nextWait = _nextWait.Task;
            }
            try
            {
                await nextWait.WaitAsync(SocketFeedRig.HangGuard);
            }
            catch (TimeoutException)
            {
                throw new TimeoutException(
                    $"Nothing waited for {length}. Runner log: {RunnerLog()}"
                );
            }
        }
    }

    private static TaskCompletionSource NewSignal() =>
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Wait(ManualClock clock, TimeSpan length, Action fire) : ITimer
    {
        public TimeSpan Length { get; } = length;

        public void Fire() => fire();

        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
            lock (clock._waits)
                clock._waits.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
