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

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Economy;

namespace NomNomzBot.Infrastructure.BackgroundServices;

/// <summary>
/// Pays every channel once for what its viewers earned before the live path paid it
/// (<see cref="EarningHistoryPayer"/>). A finished channel gets a <see cref="MarkerKey"/> configuration row, also
/// when its currency is off, so a rule switched on later never pays history. When all channels are done a global
/// row ends the job for good.
/// </summary>
public sealed class EarningHistoryBackfillService(
    IServiceScopeFactory scopeFactory,
    IRunOnceGuard runOnceGuard,
    TimeProvider clock,
    ILogger<EarningHistoryBackfillService> logger,
    IActiveInstanceGate? instanceGate = null
) : BackgroundService
{
    internal const string LeaseResourceName = "earning-history-backfill";

    /// <summary>The configuration key of the done mark; the row without a channel means: all done.</summary>
    internal const string MarkerKey = "economy:earning-history:v1";

    private static readonly TimeSpan LeaseTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Until the hand-over the outgoing version still writes sessions and wallets its own way.
        if (instanceGate is not null)
            await instanceGate.WaitUntilActiveAsync(stoppingToken);
        while (!await TryFinishAsync(stoppingToken))
            await Task.Delay(RetryAfter, clock, stoppingToken);
    }

    private async Task<bool> TryFinishAsync(CancellationToken ct)
    {
        try
        {
            await using IAsyncDisposable? lease = await runOnceGuard.TryAcquireAsync(
                LeaseResourceName,
                LeaseTtl,
                ct
            );
            return lease is not null && await RunOnceAsync(ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Earning history run failed; trying again later.");
            return false;
        }
    }

    /// <summary>Pays every channel that has no done mark. True when no channel is left.</summary>
    internal async Task<bool> RunOnceAsync(CancellationToken ct)
    {
        List<Guid> open = await LoadOpenChannelsAsync(ct);
        bool allDone = true;
        foreach (Guid broadcasterId in open)
            allDone &= await RunChannelAsync(broadcasterId, ct);
        if (allDone)
            await MarkDoneAsync(broadcasterId: null, ct);
        return allDone;
    }

    private async Task<List<Guid>> LoadOpenChannelsAsync(CancellationToken ct)
    {
        using IServiceScope scope = scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        List<Guid?> done = await db
            .Configurations.IgnoreQueryFilters()
            .Where(row => row.Key == MarkerKey)
            .Select(row => row.BroadcasterId)
            .ToListAsync(ct);
        if (done.Contains(null))
            return [];

        List<Guid> channels = await db
            .Channels.IgnoreQueryFilters()
            .Where(channel => channel.DeletedAt == null)
            .OrderBy(channel => channel.Id)
            .Select(channel => channel.Id)
            .ToListAsync(ct);
        return [.. channels.Where(channel => !done.Contains(channel))];
    }

    /// <summary>One channel in its own scope: a channel that fails does not stop the others.</summary>
    private async Task<bool> RunChannelAsync(Guid broadcasterId, CancellationToken ct)
    {
        try
        {
            using IServiceScope scope = scopeFactory.CreateScope();
            Result paid = await scope
                .ServiceProvider.GetRequiredService<EarningHistoryPayer>()
                .RunAsync(broadcasterId, ct);
            if (paid.IsFailure)
            {
                logger.LogWarning(
                    "Earning history of channel {ChannelId} waits: {Reason}",
                    broadcasterId,
                    paid.ErrorMessage
                );
                return false;
            }
            await MarkDoneAsync(broadcasterId, ct);
            return true;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Earning history of channel {ChannelId} failed; trying again later.",
                broadcasterId
            );
            return false;
        }
    }

    private async Task MarkDoneAsync(Guid? broadcasterId, CancellationToken ct)
    {
        using IServiceScope scope = scopeFactory.CreateScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        bool isMarked = await db
            .Configurations.IgnoreQueryFilters()
            .AnyAsync(row => row.BroadcasterId == broadcasterId && row.Key == MarkerKey, ct);
        if (isMarked)
            return;

        db.Configurations.Add(
            new()
            {
                BroadcasterId = broadcasterId,
                Key = MarkerKey,
                Value = clock.GetUtcNow().ToString("O", CultureInfo.InvariantCulture),
            }
        );
        await db.SaveChangesAsync(ct);
    }
}
