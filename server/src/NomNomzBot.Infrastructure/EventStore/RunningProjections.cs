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
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Domain.EventStore.Entities;

namespace NomNomzBot.Infrastructure.EventStore;

/// <summary>
/// The projection runs that go on right now. A run holds journal entries in memory, so after a change to the
/// journal it can still write what the entries said before.
/// </summary>
internal sealed class RunningProjections(
    DbContext db,
    IRunOnceGuard runOnceGuard,
    TimeProvider timeProvider
)
{
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(2);

    /// <summary>Returns when every run that began before this call has ended.</summary>
    /// <exception cref="TimeoutException">A run took longer than two minutes.</exception>
    public async Task WaitForEndAsync(CancellationToken cancellationToken)
    {
        List<ProjectionCheckpoint> checkpoints = await db.Set<ProjectionCheckpoint>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        long start = timeProvider.GetTimestamp();
        foreach (ProjectionCheckpoint checkpoint in checkpoints)
        {
            string lease = ProjectionRunner.LeaseKey(
                checkpoint.ProjectionName,
                checkpoint.BroadcasterId
            );
            while (!await IsFreeAsync(lease, cancellationToken))
            {
                if (timeProvider.GetElapsedTime(start) > LongestWait)
                    throw new TimeoutException(
                        $"The projection '{checkpoint.ProjectionName}' is still running. Try again later."
                    );
                await Task.Delay(RetryDelay, timeProvider, cancellationToken);
            }
        }
    }

    private async Task<bool> IsFreeAsync(string lease, CancellationToken cancellationToken)
    {
        await using IAsyncDisposable? taken = await runOnceGuard.TryAcquireAsync(
            lease,
            LongestWait,
            cancellationToken
        );
        return taken is not null;
    }
}
