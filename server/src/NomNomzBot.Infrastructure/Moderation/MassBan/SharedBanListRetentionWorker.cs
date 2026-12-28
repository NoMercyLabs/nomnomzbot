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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;

namespace NomNomzBot.Infrastructure.Moderation.MassBan;

/// <summary>
/// Runs <see cref="SharedBanListRetention"/> once a day, and once at start. The run-once lease keeps a
/// multi-instance deployment to one trimmer. Auto-registered as a hosted worker by <c>AddHostedWorkers</c>.
/// </summary>
public sealed class SharedBanListRetentionWorker(
    IServiceScopeFactory scopeFactory,
    IRunOnceGuard runOnceGuard,
    TimeProvider timeProvider,
    ILogger<SharedBanListRetentionWorker> logger
) : BackgroundService
{
    /// <summary>
    /// How long a list is kept after it ended, or after it was asked for when it never ran. Not a setting: the
    /// privacy policy promises this number.
    /// </summary>
    internal const int RetentionDays = 90;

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
                        "Shared ban list retention deleted {Count} ended list(s).",
                        deleted
                    );
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Shared ban list retention pass failed; retrying next tick.");
            }
        } while (await WaitForNextTickAsync(timer, stoppingToken));
    }

    private static async Task<bool> WaitForNextTickAsync(PeriodicTimer timer, CancellationToken ct)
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

    /// <summary>One pass. Internal so a test runs it without the timer. Returns the lists deleted.</summary>
    internal async Task<int> TrimOnceAsync(CancellationToken cancellationToken)
    {
        await using IAsyncDisposable? lease = await runOnceGuard.TryAcquireAsync(
            "shared-ban-list-retention",
            LeaseTtl,
            cancellationToken
        );
        if (lease is null)
            return 0;

        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        DateTime endedBefore = timeProvider.GetUtcNow().UtcDateTime.AddDays(-RetentionDays);
        return await SharedBanListRetention.TrimAsync(db, endedBefore, cancellationToken);
    }
}
