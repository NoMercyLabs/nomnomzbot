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

using System.Threading.RateLimiting;

namespace NomNomzBot.Infrastructure.Twitch.WebApi;

/// <summary>
/// At most <see cref="CallsPerMinute"/> web-API calls per channel owner per minute; a call over the budget is
/// refused at once, never queued. Singleton: the budget is process-wide.
/// </summary>
public sealed class TwitchWebCallBudget : IDisposable
{
    public const int CallsPerMinute = 6;

    private readonly PartitionedRateLimiter<Guid> _limiter = PartitionedRateLimiter.Create<
        Guid,
        Guid
    >(broadcasterId =>
        RateLimitPartition.GetFixedWindowLimiter(
            broadcasterId,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = CallsPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }
        )
    );

    public bool TryTake(Guid broadcasterId)
    {
        using RateLimitLease lease = _limiter.AttemptAcquire(broadcasterId);
        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
