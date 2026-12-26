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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Interfaces;

namespace NomNomzBot.Infrastructure.Identity.Jobs;

/// <summary>Runs <see cref="ChannelPurgeService"/> once after a start and then once a day.</summary>
public sealed class ChannelPurgeWorker(
    IServiceScopeFactory scopeFactory,
    IRunOnceGuard runOnceGuard,
    TimeProvider timeProvider,
    ILogger<ChannelPurgeWorker> logger
) : BackgroundService
{
    // A start is busy, and during a release the old copy still runs: the first purge waits for both.
    internal static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan LeaseTtl = TimeSpan.FromHours(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan wait = StartDelay;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(wait, timeProvider, stoppingToken);
                wait = Interval;
                int purged = await RunOnceAsync(stoppingToken);
                if (purged > 0)
                    logger.LogInformation("Purged {Count} deleted channel(s) for good.", purged);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "The purge of deleted channels failed; the next run tries again."
                );
            }
        }
    }

    /// <summary>One pass. Internal so a test runs it without the timer. Returns the channels purged.</summary>
    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        await using IAsyncDisposable? lease = await runOnceGuard.TryAcquireAsync(
            "channel-purge",
            LeaseTtl,
            ct
        );
        if (lease is null)
            return 0;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        return await scope
            .ServiceProvider.GetRequiredService<ChannelPurgeService>()
            .PurgeDueAsync(ct);
    }
}
