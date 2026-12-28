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
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Owns the work a caller does not wait for. A stop of the bot, or disposing the services, waits for that work;
/// work that outlasts the drain limit is canceled. A failure is logged.
/// </summary>
[RegisteredByHand]
public sealed class DetachedWork(ILogger<DetachedWork> logger)
    : IHostedService,
        IAsyncDisposable,
        IDisposable
{
    private static readonly TimeSpan DrainLimit = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<Task, bool> _running = new();
    private readonly CancellationTokenSource _stopping = new();

    public Task Run(Func<CancellationToken, Task> work) => Track(Task.Run(() => GuardAsync(work)));

    /// <summary>
    /// Like <see cref="Run"/>, but starts on the calling thread and runs there up to its first wait. For work a
    /// timer or a queue starts, where that order is part of the behavior.
    /// </summary>
    public Task RunNow(Func<CancellationToken, Task> work) => Track(GuardAsync(work));

    private Task Track(Task task)
    {
        _running.TryAdd(task, true);
        _ = task.ContinueWith(
            finished => _running.TryRemove(finished, out _),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
        return task;
    }

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => DrainAsync();

    public async ValueTask DisposeAsync() => await DrainAsync();

    // A synchronous dispose of the services cannot wait without blocking, so it only tells the work to end.
    public void Dispose() => _stopping.Cancel();

    private async Task GuardAsync(Func<CancellationToken, Task> work)
    {
        try
        {
            await work(_stopping.Token);
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            logger.LogWarning("Detached work was canceled because the bot stops");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Detached work failed");
        }
    }

    private async Task DrainAsync()
    {
        if (await EndsWithinLimitAsync())
            return;

        await _stopping.CancelAsync();
        if (!await EndsWithinLimitAsync())
            logger.LogError("Detached work still runs after it was canceled");
    }

    private async Task<bool> EndsWithinLimitAsync()
    {
        try
        {
            await AllEndedAsync().WaitAsync(DrainLimit);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    // Running work can start more work, so look again until none is left.
    private async Task AllEndedAsync()
    {
        Task[] pending = [.. _running.Keys.Where(task => !task.IsCompleted)];
        while (pending.Length > 0)
        {
            await Task.WhenAll(pending);
            pending = [.. _running.Keys.Where(task => !task.IsCompleted)];
        }
    }
}
