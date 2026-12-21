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
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Economy.Enums;

namespace NomNomzBot.Infrastructure.BackgroundServices;

/// <summary>
/// Pays the WatchTime earning rule. Every minute it takes each open, presence-confirmed
/// <see cref="WatchSession"/> of a channel whose WatchTime rule is on and hands the session's seconds to
/// <see cref="ICurrencyEarningService.ApplyWatchTimeBatchAsync"/>, which pays once per full window and never twice
/// for the same window. A rule without a window pays every <see cref="DefaultWindowSeconds"/> seconds. The tick
/// runs under <see cref="IRunOnceGuard"/> so two API instances during a deploy do not both sweep.
/// </summary>
public sealed class WatchTimeEarningWorker(
    IServiceProvider serviceProvider,
    ILogger<WatchTimeEarningWorker> logger
) : BackgroundService
{
    internal const int DefaultWindowSeconds = 300;
    internal const string LeaseResourceName = "watch-time-earning";
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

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

        Dictionary<Guid, int> windowByChannel = await db
            .EarningRules.Where(rule =>
                rule.Source == EarningSource.WatchTime && rule.IsEnabled && rule.DeletedAt == null
            )
            .ToDictionaryAsync(
                rule => rule.BroadcasterId,
                rule => rule.UnitWindowSeconds ?? DefaultWindowSeconds,
                ct
            );
        if (windowByChannel.Count == 0)
            return;

        List<Guid> channelIds = [.. windowByChannel.Keys];
        List<WatchSession> sessions = await db
            .WatchSessions.Where(session =>
                session.EndedAt == null
                && session.PresenceConfirmed
                && session.StreamId != null
                && channelIds.Contains(session.BroadcasterId)
            )
            .ToListAsync(ct);

        foreach (
            IGrouping<
                (Guid BroadcasterId, string? StreamId),
                WatchSession
            > group in sessions.GroupBy(session => (session.BroadcasterId, session.StreamId))
        )
        {
            WatchTimeBatchRequest request = new(
                [
                    .. group.Select(session => new WatchTimeViewer(
                        session.ViewerUserId,
                        (int)Math.Min(session.DurationSeconds, int.MaxValue),
                        PresenceVerified: true,
                        RoleLevel: null
                    )),
                ],
                windowByChannel[group.Key.BroadcasterId],
                group.Key.StreamId
            );
            await earning.ApplyWatchTimeBatchAsync(group.Key.BroadcasterId, request, ct);
        }
    }
}
