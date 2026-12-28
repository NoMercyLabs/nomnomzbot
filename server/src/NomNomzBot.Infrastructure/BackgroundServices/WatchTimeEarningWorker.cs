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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Domain.Economy.Enums;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Economy;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.BackgroundServices;

/// <summary>
/// Pays the WatchTime earning rule. Every minute it takes the presence-confirmed watch sessions of each stream
/// that is live or ended less than <see cref="AfterStream"/> ago, on every main channel whose WatchTime rule is
/// on and on the Kick and YouTube channels linked to it, and
/// hands them to <see cref="ICurrencyEarningService.ApplyWatchTimeBatchAsync"/>, which pays once per full window and
/// never twice for the same window. The tick runs under <see cref="IRunOnceGuard"/> so two API instances during a
/// deploy do not both sweep.
/// </summary>
public sealed class WatchTimeEarningWorker(
    IServiceProvider serviceProvider,
    ILogger<WatchTimeEarningWorker> logger
) : BackgroundService
{
    internal const string LeaseResourceName = "watch-time-earning";
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    /// <summary>How long after its end a stream is still paid, so a restart does not lose the last windows.</summary>
    internal static readonly TimeSpan AfterStream = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(Interval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await RunIterationAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Watch-time earning sweep failed; retrying next tick.");
            }
        }
    }

    internal async Task RunIterationAsync(CancellationToken ct)
    {
        using IServiceScope scope = serviceProvider.CreateScope();
        IRunOnceGuard guard = scope.ServiceProvider.GetRequiredService<IRunOnceGuard>();
        await using IAsyncDisposable? lease = await guard.TryAcquireAsync(
            LeaseResourceName,
            Interval,
            ct
        );
        if (lease is null)
            return; // another instance runs this tick.

        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ICurrencyEarningService earning =
            scope.ServiceProvider.GetRequiredService<ICurrencyEarningService>();

        TimeProvider clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();

        Dictionary<Guid, int?> windowByChannel = await db
            .EarningRules.Where(rule =>
                rule.Source == EarningSource.WatchTime && rule.IsEnabled && rule.DeletedAt == null
            )
            .ToDictionaryAsync(rule => rule.BroadcasterId, rule => rule.UnitWindowSeconds, ct);

        DateTime endedAfter = clock.GetUtcNow().UtcDateTime - AfterStream;
        foreach ((Guid mainChannelId, int? windowSeconds) in windowByChannel)
        {
            // The rule of the main channel counts; one left on a linked Kick or YouTube channel does nothing.
            if (await ConfigOwner.ResolveAsync(db, mainChannelId, ct) != mainChannelId)
                continue;

            List<Guid> channels = await ConfigOwner.ChannelsRunningAsync(db, mainChannelId, ct);
            foreach (Guid channelId in channels)
                await PayChannelAsync(db, earning, channelId, windowSeconds, endedAfter, ct);
        }
    }

    /// <summary>Pays the viewers of the recent streams of one channel, by the window of the main channel's rule.</summary>
    private static async Task PayChannelAsync(
        IApplicationDbContext db,
        ICurrencyEarningService earning,
        Guid channelId,
        int? windowSeconds,
        DateTime endedAfter,
        CancellationToken ct
    )
    {
        List<StreamSpan> streams = await StreamSpan.LoadAsync(db, channelId, ct);
        foreach (StreamSpan stream in streams.Where(stream => stream.End >= endedAfter))
        {
            WatchTimeBatchRequest? batch = await WatchTimeEarningBatches.ForStreamAsync(
                db,
                channelId,
                stream,
                windowSeconds,
                fromHistory: false,
                ct
            );
            if (batch is not null)
                await earning.ApplyWatchTimeBatchAsync(channelId, batch, ct);
        }
    }
}
