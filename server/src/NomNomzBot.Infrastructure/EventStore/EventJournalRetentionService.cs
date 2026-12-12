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

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;

namespace NomNomzBot.Infrastructure.EventStore;

/// <summary>
/// Runs <see cref="EventJournalRetention"/> once a day. The age comes from <c>EventStore:RetentionDays</c>
/// (default 30). A value of 0 turns the trim off. The run-once lease keeps a multi-instance deployment to one
/// trimmer. Auto-registered as a hosted worker by <c>AddHostedWorkers</c>.
/// </summary>
public sealed class EventJournalRetentionService(
    IServiceScopeFactory scopeFactory,
    IRunOnceGuard runOnceGuard,
    IConfiguration configuration,
    TimeProvider timeProvider,
    ILogger<EventJournalRetentionService> logger
) : BackgroundService
{
    private const int DefaultRetentionDays = 30;
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);
    private static readonly TimeSpan LeaseTtl = TimeSpan.FromHours(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(Interval);
        do
        {
            try
            {
                int deleted = await TrimOnceAsync(stoppingToken);
                if (deleted > 0)
                    logger.LogInformation(
                        "Event journal retention deleted {Count} old operational row(s).",
                        deleted
                    );
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Event journal retention pass failed; retrying next tick.");
            }
        } while (await WaitForNextTickAsync(timer, stoppingToken));
    }

    private async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>One pass. Internal so a test runs it without the timer. Returns the rows deleted.</summary>
    internal async Task<int> TrimOnceAsync(CancellationToken cancellationToken)
    {
        int retentionDays = configuration.GetValue(
            "EventStore:RetentionDays",
            DefaultRetentionDays
        );
        if (retentionDays <= 0)
            return 0;

        await using IAsyncDisposable? lease = await runOnceGuard.TryAcquireAsync(
            "eventstore-journal-retention",
            LeaseTtl,
            cancellationToken
        );
        if (lease is null)
            return 0;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        DateTime cutoffUtc = timeProvider.GetUtcNow().UtcDateTime.AddDays(-retentionDays);
        return await EventJournalRetention.TrimAsync(db, cutoffUtc, cancellationToken);
    }
}
