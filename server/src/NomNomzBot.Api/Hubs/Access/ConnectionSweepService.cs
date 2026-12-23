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

using NomNomzBot.Infrastructure.Platform.Security;

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>
/// Runs every sweeper at once after an access change written by this process, and every 15 seconds for what
/// another process wrote or what ran out by time. A failure is logged and the loop continues.
/// </summary>
public sealed class ConnectionSweepService(
    IEnumerable<IConnectionSweeper> sweepers,
    AccessChangeSignal signal,
    TimeProvider timeProvider,
    ILogger<ConnectionSweepService> logger
) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(Interval, timeProvider);
        Task tick = timer.WaitForNextTickAsync(stoppingToken).AsTask();
        Task changed = signal.WaitAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            Task woke = await Task.WhenAny(tick, changed).ConfigureAwait(false);
            await woke.ConfigureAwait(false);
            if (woke == tick)
                tick = timer.WaitForNextTickAsync(stoppingToken).AsTask();
            else
                changed = signal.WaitAsync(stoppingToken);

            await SweepAllAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task SweepAllAsync(CancellationToken cancellationToken)
    {
        foreach (IConnectionSweeper sweeper in sweepers)
        {
            try
            {
                await sweeper.SweepAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "{Sweeper} failed", sweeper.GetType().Name);
            }
        }
    }
}
