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

using NomNomzBot.Application.Common.Interfaces;
using StackExchange.Redis;

namespace NomNomzBot.Infrastructure.Platform.Deployment;

/// <summary>
/// The full/SaaS rate-limiter counter store (platform-conventions §3.7): an atomic fixed-window counter in Redis
/// so the per-user / per-IP budgets hold cluster-wide across the stateless replica pool. The hit and its end time are
/// one script: as two calls, a bot that stopped between them left a counter that never ended, and the Stream Deck of
/// a live channel stayed refused for 299,643 requests (2026-12-27). A counter that has no end time gets one at its
/// next hit, so it also frees one that is stuck already.
/// </summary>
public sealed class RedisRateLimiterPartitionStore : IRateLimiterPartitionStore
{
    internal const string KeyPrefix = "nomnomzbot:ratelimit:";

    // Answers the count and the milliseconds until the window ends.
    private const string HitScript = """
        local count = redis.call('INCR', KEYS[1])
        local left = redis.call('PTTL', KEYS[1])
        if left < 0 then
          redis.call('PEXPIRE', KEYS[1], ARGV[1])
          left = tonumber(ARGV[1])
        end
        return { count, left }
        """;

    private readonly IConnectionMultiplexer _redis;

    public RedisRateLimiterPartitionStore(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task<RateLimitLease> AcquireAsync(
        string partitionKey,
        int permitLimit,
        TimeSpan window,
        CancellationToken cancellationToken = default
    )
    {
        IDatabase db = _redis.GetDatabase();
        RedisKey key = KeyPrefix + partitionKey;

        RedisResult answer = await db.ScriptEvaluateAsync(
            HitScript,
            [key],
            [(long)window.TotalMilliseconds]
        );
        long[] hit = ((long[]?)answer)!;
        long count = hit[0];

        bool acquired = count <= permitLimit;
        int remaining = (int)Math.Max(0, permitLimit - count);
        TimeSpan retryAfter = acquired ? TimeSpan.Zero : TimeSpan.FromMilliseconds(hit[1]);

        return new(acquired, remaining, retryAfter);
    }
}
