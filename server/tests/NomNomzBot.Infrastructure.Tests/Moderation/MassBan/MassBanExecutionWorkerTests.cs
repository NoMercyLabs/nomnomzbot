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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Infrastructure.Moderation.MassBan;
using NomNomzBot.Infrastructure.Platform.Transport.Helix;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Moderation.MassBan;

/// <summary>
/// Proves the worker sizes each tick from the rate-limit headers the Helix handler observed: a nearly empty
/// bucket shrinks the tick, and a tick with no observation or a full bucket runs the normal size.
/// </summary>
public sealed class MassBanExecutionWorkerTests
{
    private static readonly MassBanTarget[] Targets =
    [
        new("1001", "storm"),
        new("1002", "storm"),
        new("1003", "storm"),
    ];

    private static async Task<MassBanTestWorld> QueuedWorldAsync()
    {
        MassBanTestWorld world = new();
        world.OwnChannel("own1", "stoney");
        (
            await world
                .Consent()
                .RequestAsync(MassBanTestWorld.Operator, "Stoney", Targets, new([], []))
        )
            .IsSuccess.Should()
            .BeTrue();
        return world;
    }

    private static MassBanExecutionWorker WorkerFor(
        MassBanTestWorld world,
        TwitchRateLimiter limiter
    )
    {
        IRunOnceGuard guard = Substitute.For<IRunOnceGuard>();
        guard
            .TryAcquireAsync(Arg.Any<string>(), Arg.Any<TimeSpan>(), Arg.Any<CancellationToken>())
            .Returns(Substitute.For<IAsyncDisposable>());

        ServiceCollection services = new();
        services.AddSingleton(guard);
        services.AddSingleton<ITwitchRateLimiter>(limiter);
        services.AddSingleton(world.Executor());
        services.AddSingleton<IMassBanConsentService>(world.Consent());
        services.AddSingleton<IMassBanTakeBackService>(world.TakeBack());
        return new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            world.Clock,
            NullLogger<MassBanExecutionWorker>.Instance
        );
    }

    private static async Task<int> BannedCountAsync(MassBanTestWorld world)
    {
        world.Db.ChangeTracker.Clear();
        return await world
            .Db.MassBanBatches.SelectMany(b => b.Targets)
            .CountAsync(t => t.ProcessedAt != null);
    }

    [Fact]
    public async Task A_tick_sends_the_waiting_notice_and_stamps_the_batch()
    {
        MassBanTestWorld world = await QueuedWorldAsync();
        world.Chat.ClearReceivedCalls();

        await WorkerFor(world, new(world.Clock)).TickAsync(CancellationToken.None);

        world.Db.ChangeTracker.Clear();
        (await world.Db.MassBanBatches.SingleAsync()).NoticeSentAt.Should().NotBeNull();
        await world
            .Chat.Received(1)
            .SendMessageAsync(world.OwnChannelId, "line:started", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_nearly_empty_bucket_shrinks_the_tick()
    {
        MassBanTestWorld world = await QueuedWorldAsync();
        TwitchRateLimiter limiter = new(world.Clock);
        limiter.Observe(
            "mod-bucket",
            limit: 800,
            remaining: 2,
            resetsAt: world.Clock.GetUtcNow().AddSeconds(30)
        );

        await WorkerFor(world, limiter).TickAsync(CancellationToken.None);

        (await BannedCountAsync(world))
            .Should()
            .Be(1, "two points left keep a reserve and leave room for one ban");
    }

    [Fact]
    public async Task A_full_bucket_runs_the_normal_tick()
    {
        MassBanTestWorld world = await QueuedWorldAsync();
        TwitchRateLimiter limiter = new(world.Clock);
        limiter.Observe(
            "mod-bucket",
            limit: 800,
            remaining: 800,
            resetsAt: world.Clock.GetUtcNow().AddSeconds(30)
        );

        await WorkerFor(world, limiter).TickAsync(CancellationToken.None);

        (await BannedCountAsync(world)).Should().Be(3);
    }

    [Fact]
    public async Task A_bucket_whose_window_has_reset_no_longer_shrinks_the_tick()
    {
        MassBanTestWorld world = await QueuedWorldAsync();
        TwitchRateLimiter limiter = new(world.Clock);
        limiter.Observe(
            "mod-bucket",
            limit: 800,
            remaining: 2,
            resetsAt: world.Clock.GetUtcNow().AddSeconds(30)
        );
        world.Clock.Advance(TimeSpan.FromSeconds(31));

        await WorkerFor(world, limiter).TickAsync(CancellationToken.None);

        (await BannedCountAsync(world)).Should().Be(3);
    }
}
