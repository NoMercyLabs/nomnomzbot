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
using Microsoft.Extensions.Logging;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Work the caller does not wait for, one piece at a time and in order per lane. A socket that receives both events
/// and answers hands its events over here: a handler that asks something over the same socket would otherwise wait
/// for an answer the socket cannot read until that handler is done.
/// </summary>
public sealed class OrderedWork(ILogger logger, DetachedWork detached)
{
    /// <summary>A lane whose work never ends takes no more than this, so it cannot fill the memory.</summary>
    public const int LaneLimit = 5000;

    private readonly ConcurrentDictionary<string, Lane> _lanes = new(StringComparer.Ordinal);

    private sealed class Lane
    {
        public Lock Gate { get; } = new();
        public Task Tail { get; set; } = Task.CompletedTask;
        public int Waiting { get; set; }
    }

    public void Enqueue(string laneName, Func<Task> work)
    {
        Lane lane = _lanes.GetOrAdd(laneName, _ => new());
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task previous;
        lock (lane.Gate)
        {
            if (lane.Waiting >= LaneLimit)
            {
                logger.LogWarning("Lane {Lane} is full; a piece of work was dropped", laneName);
                return;
            }

            lane.Waiting++;
            previous = lane.Tail;
            lane.Tail = done.Task;
        }

        // A stop of the bot waits for the lanes too; queued work is already running, so it is waited for as well.
        _ = detached.RunNow(_ => RunAsync(laneName, lane, previous, work, done));
    }

    private async Task RunAsync(
        string laneName,
        Lane lane,
        Task previous,
        Func<Task> work,
        TaskCompletionSource done
    )
    {
        await previous;
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Work in lane {Lane} failed", laneName);
        }
        finally
        {
            lock (lane.Gate)
                lane.Waiting--;
            done.SetResult();
        }
    }
}
