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

using FluentAssertions;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Infrastructure.Platform.Deployment;
using StackExchange.Redis;

namespace NomNomzBot.Infrastructure.Tests.Platform.Deployment;

/// <summary>
/// The rate limit counter against a real Redis (CI starts one). On 2026-12-27 a live counter had no end time and had
/// refused one app for 299,643 requests: the bot had stopped between the count and the end time.
/// </summary>
public sealed class RedisRateLimiterPartitionStoreTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    /// <summary>Skips on a machine without a Redis for tests; CI always names one.</summary>
    private sealed class RedisFactAttribute : FactAttribute
    {
        public RedisFactAttribute()
        {
            if (Connection is null)
                Skip =
                    "Set NNZ_TEST_REDIS_CONNECTION to a Redis for tests, for example localhost:6379.";
        }
    }

    private static string? Connection =>
        Environment.GetEnvironmentVariable("NNZ_TEST_REDIS_CONNECTION");

    [RedisFact]
    public async Task A_counter_without_an_end_time_is_free_again_after_one_window()
    {
        await using ConnectionMultiplexer redis = await ConnectionMultiplexer.ConnectAsync(
            Connection!
        );
        IDatabase db = redis.GetDatabase();
        string partition = $"test:{Guid.NewGuid()}";
        string key = RedisRateLimiterPartitionStore.KeyPrefix + partition;
        await db.StringSetAsync(key, 299_643);

        RateLimitLease lease = await new RedisRateLimiterPartitionStore(redis).AcquireAsync(
            partition,
            120,
            Window
        );

        lease.IsAcquired.Should().BeFalse("this window is still full");
        lease.RetryAfter.Should().BePositive().And.BeLessThanOrEqualTo(Window);
        (await db.KeyTimeToLiveAsync(key)).Should().NotBeNull("the counter has to end");
        await db.KeyDeleteAsync(key);
    }

    [RedisFact]
    public async Task A_window_lets_its_limit_through_and_later_hits_do_not_make_it_longer()
    {
        await using ConnectionMultiplexer redis = await ConnectionMultiplexer.ConnectAsync(
            Connection!
        );
        RedisRateLimiterPartitionStore store = new(redis);
        IDatabase db = redis.GetDatabase();
        string partition = $"test:{Guid.NewGuid()}";
        string key = RedisRateLimiterPartitionStore.KeyPrefix + partition;

        List<bool> answers = [(await store.AcquireAsync(partition, 2, Window)).IsAcquired];
        TimeSpan? leftAfterFirst = await db.KeyTimeToLiveAsync(key);
        await Task.Delay(50);
        for (int hit = 0; hit < 2; hit++)
            answers.Add((await store.AcquireAsync(partition, 2, Window)).IsAcquired);
        TimeSpan? leftAfterLast = await db.KeyTimeToLiveAsync(key);

        answers.Should().Equal(true, true, false);
        leftAfterFirst.Should().NotBeNull();
        leftAfterLast.Should().BeLessThan(leftAfterFirst!.Value, "only the first hit sets the end");
        await db.KeyDeleteAsync(key);
    }
}
