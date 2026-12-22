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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Contracts.Kick;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Analytics;
using NomNomzBot.Infrastructure.Chat.Kick;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Commands.Jobs;
using NomNomzBot.Infrastructure.Identity.Jobs;
using NomNomzBot.Infrastructure.Moderation.RaidDefence;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Rewards.Jobs;
using NomNomzBot.Infrastructure.Stream;
using NomNomzBot.Infrastructure.Stream.AdBreak;
using NomNomzBot.Infrastructure.Stream.AutoShoutout;
using NomNomzBot.Infrastructure.Stream.Clips;
using NomNomzBot.Infrastructure.Tests.Common;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.BackgroundServices;

/// <summary>
/// Background workers with an outside effect (chat posts, Twitch and Kick calls, timers that fulfil) run on
/// the ACTIVE colour of a blue/green deploy only. A standby colour does no work in a tick and starts the moment
/// it becomes active (WP-XTR-57).
/// </summary>
public sealed class WorkerStandbyGateTests
{
    private static IActiveInstanceGate Gate(bool active)
    {
        IActiveInstanceGate gate = Substitute.For<IActiveInstanceGate>();
        gate.IsActiveInstance.Returns(active);
        gate.WaitUntilActiveAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        return gate;
    }

    /// <summary>Opens a real scope over an empty provider and counts the openings: no scope, no work.</summary>
    private sealed class CountingScopeFactory : IServiceScopeFactory
    {
        public int Opened { get; private set; }

        public IServiceScope CreateScope()
        {
            Opened++;
            return new ServiceCollection().BuildServiceProvider().CreateScope();
        }
    }

    // The worker starts its work in a tick; the empty provider then refuses the first service it asks for.
    private static async Task RunTickAsync(Func<Task> tick)
    {
        try
        {
            await tick();
        }
        catch (InvalidOperationException) { }
    }

    private static async Task AssertWorksOnlyWhenActiveAsync(
        Func<IActiveInstanceGate, CountingScopeFactory, Func<Task>> buildTick
    )
    {
        CountingScopeFactory standbyScopes = new();
        await RunTickAsync(buildTick(Gate(false), standbyScopes));
        standbyScopes.Opened.Should().Be(0, "a standby colour does no work in a tick");

        CountingScopeFactory activeScopes = new();
        await RunTickAsync(buildTick(Gate(true), activeScopes));
        activeScopes.Opened.Should().BeGreaterThan(0, "the active colour does the work");
    }

    [Fact]
    public Task Scheduled_pipeline_expiry_fires_due_tasks_on_the_active_colour_only() =>
        AssertWorksOnlyWhenActiveAsync(
            (gate, scopes) =>
                () =>
                    new ScheduledPipelineExpiryService(
                        scopes,
                        Substitute.For<IScheduledPipelineDispatcher>(),
                        TimeProvider.System,
                        NullLogger<ScheduledPipelineExpiryService>.Instance,
                        gate
                    ).TickAsync(CancellationToken.None)
        );

    [Fact]
    public Task Redemption_timer_expiry_fulfils_on_the_active_colour_only() =>
        AssertWorksOnlyWhenActiveAsync(
            (gate, scopes) =>
                () =>
                    new RedemptionTimerExpiryService(
                        scopes,
                        TimeProvider.System,
                        NullLogger<RedemptionTimerExpiryService>.Instance,
                        gate
                    ).TickAsync(CancellationToken.None)
        );

    [Fact]
    public Task Kick_subscription_reconcile_runs_on_the_active_colour_only() =>
        AssertWorksOnlyWhenActiveAsync(
            (gate, scopes) =>
                () =>
                    new KickEventSubscriptionWorker(
                        scopes,
                        Substitute.For<IKickApiClient>(),
                        TimeProvider.System,
                        NullLogger<KickEventSubscriptionWorker>.Instance,
                        gate
                    ).TickAsync(CancellationToken.None)
        );

    [Fact]
    public Task Raid_wave_sweep_runs_on_the_active_colour_only() =>
        AssertWorksOnlyWhenActiveAsync(
            (gate, scopes) =>
                () =>
                    new RaidWaveSweepWorker(
                        scopes,
                        NullLogger<RaidWaveSweepWorker>.Instance,
                        gate
                    ).SweepOnceAsync(CancellationToken.None)
        );

    [Fact]
    public Task Chatter_presence_poll_runs_on_the_active_colour_only() =>
        AssertWorksOnlyWhenActiveAsync(
            (gate, scopes) =>
                () =>
                    new ChatterPresencePollService(
                        scopes,
                        TimeProvider.System,
                        NullLogger<ChatterPresencePollService>.Instance,
                        new(
                            scopes,
                            new SongRequestQueueStore(),
                            NullLogger<AbsentRequesterSweep>.Instance
                        ),
                        gate
                    ).TickAsync(CancellationToken.None)
        );

    [Fact]
    public Task Community_standing_reconcile_runs_on_the_active_colour_only() =>
        AssertWorksOnlyWhenActiveAsync(
            (gate, scopes) =>
                () =>
                    new CommunityStandingReconcileService(
                        scopes,
                        NullLogger<CommunityStandingReconcileService>.Instance,
                        gate
                    ).TickAsync(CancellationToken.None)
        );

    [Fact]
    public Task Management_role_reconcile_runs_on_the_active_colour_only() =>
        AssertWorksOnlyWhenActiveAsync(
            (gate, scopes) =>
                () =>
                    new ManagementRoleReconcileService(
                        scopes,
                        NullLogger<ManagementRoleReconcileService>.Instance,
                        gate
                    ).TickAsync(CancellationToken.None)
        );

    [Fact]
    public Task User_profile_hydration_runs_on_the_active_colour_only() =>
        AssertWorksOnlyWhenActiveAsync(
            (gate, scopes) =>
                () =>
                    new UserProfileHydrationService(
                        scopes,
                        NullLogger<UserProfileHydrationService>.Instance,
                        gate
                    ).TickAsync(CancellationToken.None)
        );

    [Fact]
    public async Task Ad_break_end_scheduler_ticks_on_the_active_colour_only()
    {
        IAdBreakEndScheduler scheduler = Substitute.For<IAdBreakEndScheduler>();
        await new AdBreakEndWorker(
            scheduler,
            TimeProvider.System,
            NullLogger<AdBreakEndWorker>.Instance,
            Gate(false)
        ).TickAsync(CancellationToken.None);
        await scheduler.DidNotReceive().ProcessDueAsync(Arg.Any<CancellationToken>());

        await new AdBreakEndWorker(
            scheduler,
            TimeProvider.System,
            NullLogger<AdBreakEndWorker>.Instance,
            Gate(true)
        ).TickAsync(CancellationToken.None);
        await scheduler.Received(1).ProcessDueAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ad_schedule_warner_ticks_on_the_active_colour_only()
    {
        IAdScheduleWarner warner = Substitute.For<IAdScheduleWarner>();
        await new AdScheduleWorker(
            warner,
            TimeProvider.System,
            NullLogger<AdScheduleWorker>.Instance,
            Gate(false)
        ).TickAsync(CancellationToken.None);
        await warner.DidNotReceive().ProcessAsync(Arg.Any<CancellationToken>());

        await new AdScheduleWorker(
            warner,
            TimeProvider.System,
            NullLogger<AdScheduleWorker>.Instance,
            Gate(true)
        ).TickAsync(CancellationToken.None);
        await warner.Received(1).ProcessAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ad_scheduler_ticks_on_the_active_colour_only()
    {
        IAdSchedulerService scheduler = Substitute.For<IAdSchedulerService>();
        await new AdSchedulerWorker(
            scheduler,
            TimeProvider.System,
            NullLogger<AdSchedulerWorker>.Instance,
            Gate(false)
        ).TickAsync(CancellationToken.None);
        await scheduler.DidNotReceive().ProcessAsync(Arg.Any<CancellationToken>());

        await new AdSchedulerWorker(
            scheduler,
            TimeProvider.System,
            NullLogger<AdSchedulerWorker>.Instance,
            Gate(true)
        ).TickAsync(CancellationToken.None);
        await scheduler.Received(1).ProcessAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Auto_shoutout_ticks_both_platforms_on_the_active_colour_only()
    {
        IAutoShoutoutScheduler twitch = Substitute.For<IAutoShoutoutScheduler>();
        IYouTubeAutoShoutoutScheduler youTube = Substitute.For<IYouTubeAutoShoutoutScheduler>();
        await new AutoShoutoutWorker(
            twitch,
            youTube,
            TimeProvider.System,
            NullLogger<AutoShoutoutWorker>.Instance,
            Gate(false)
        ).TickAsync(CancellationToken.None);
        await twitch.DidNotReceive().ProcessDueAsync(Arg.Any<CancellationToken>());
        await youTube.DidNotReceive().ProcessDueAsync(Arg.Any<CancellationToken>());

        await new AutoShoutoutWorker(
            twitch,
            youTube,
            TimeProvider.System,
            NullLogger<AutoShoutoutWorker>.Instance,
            Gate(true)
        ).TickAsync(CancellationToken.None);
        await twitch.Received(1).ProcessDueAsync(Arg.Any<CancellationToken>());
        await youTube.Received(1).ProcessDueAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Clip_detector_ticks_on_the_active_colour_only()
    {
        IClipDetector detector = Substitute.For<IClipDetector>();
        await new ClipDetectorWorker(
            detector,
            TimeProvider.System,
            NullLogger<ClipDetectorWorker>.Instance,
            Gate(false)
        ).TickAsync(CancellationToken.None);
        await detector.DidNotReceive().ProcessAsync(Arg.Any<CancellationToken>());

        await new ClipDetectorWorker(
            detector,
            TimeProvider.System,
            NullLogger<ClipDetectorWorker>.Instance,
            Gate(true)
        ).TickAsync(CancellationToken.None);
        await detector.Received(1).ProcessAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Shoutout_queue_releases_on_the_active_colour_only()
    {
        IShoutoutQueue queue = Substitute.For<IShoutoutQueue>();
        await BuildShoutoutWorker(queue, Gate(false)).TickAsync(CancellationToken.None);
        await queue.DidNotReceive().RecoverAsync(Arg.Any<CancellationToken>());

        await BuildShoutoutWorker(queue, Gate(true)).TickAsync(CancellationToken.None);
        await queue.Received(1).RecoverAsync(Arg.Any<CancellationToken>());
    }

    private static ShoutoutQueueWorker BuildShoutoutWorker(
        IShoutoutQueue queue,
        IActiveInstanceGate gate
    ) =>
        new(
            queue,
            Substitute.For<IOutboundSanctionAccessor>(),
            Substitute.For<IChannelRegistry>(),
            new CountingScopeFactory(),
            TimeProvider.System,
            NullLogger<ShoutoutQueueWorker>.Instance,
            gate
        );

    [Fact]
    public async Task Held_music_writes_are_sent_only_once_this_colour_is_active()
    {
        IMusicWriteQueue queue = Substitute.For<IMusicWriteQueue>();
        TaskCompletionSource becomesActive = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        IActiveInstanceGate gate = Gate(false);
        gate.WaitUntilActiveAsync(Arg.Any<CancellationToken>()).Returns(becomesActive.Task);
        MusicHeldWriteFlushHostedService sut = new(
            queue,
            NullLogger<MusicHeldWriteFlushHostedService>.Instance,
            gate
        );

        await sut.StartAsync(CancellationToken.None);
        await Task.Delay(100, CancellationToken.None);
        await queue.DidNotReceive().FlushAllAsync(Arg.Any<CancellationToken>());

        becomesActive.SetResult();
        await TestWait.UntilAsync(
            () => queue.ReceivedCalls().Any(),
            "the flush after the colour became active"
        );
        await queue.Received(1).FlushAllAsync(Arg.Any<CancellationToken>());
        await sut.StopAsync(CancellationToken.None);
    }
}
