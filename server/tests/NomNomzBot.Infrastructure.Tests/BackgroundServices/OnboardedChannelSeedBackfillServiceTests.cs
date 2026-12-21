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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.BackgroundServices;
using NomNomzBot.Infrastructure.Tests.Identity;

namespace NomNomzBot.Infrastructure.Tests.BackgroundServices;

/// <summary>
/// Proves the startup backfill re-fires the onboarding seed pipeline for already-onboarded channels: it
/// publishes exactly one <c>ChannelOnboardedEvent</c> per onboarded channel — carrying that channel's real
/// identity fields — and skips channels that never onboarded, so the seed handlers run for existing installs
/// (e.g. stoney, who onboarded before the pipeline existed) without re-firing for un-onboarded rows.
/// </summary>
public sealed class OnboardedChannelSeedBackfillServiceTests
{
    [Fact]
    public async Task Backfill_publishes_one_event_per_onboarded_channel_with_its_identity()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid onboardedA = Guid.Parse("0192a000-0000-7000-8000-00000000d001");
        Guid onboardedB = Guid.Parse("0192a000-0000-7000-8000-00000000d002");
        Guid notOnboarded = Guid.Parse("0192a000-0000-7000-8000-00000000d003");

        db.Channels.Add(Channel(onboardedA, "tw-a", "stoney", isOnboarded: true));
        db.Channels.Add(Channel(onboardedB, "tw-b", "second", isOnboarded: true));
        db.Channels.Add(Channel(notOnboarded, "tw-c", "draft", isOnboarded: false));
        await db.SaveChangesAsync();

        RecordingEventBus bus = new();
        OnboardedChannelSeedBackfillService sut = NewService(db, bus, new SharedFakeRunOnceGuard());

        await sut.StartAsync(CancellationToken.None);
        if (sut.ExecuteTask is not null)
            await sut.ExecuteTask;
        await sut.StopAsync(CancellationToken.None);

        List<ChannelOnboardedEvent> published = [.. bus.Published.OfType<ChannelOnboardedEvent>()];

        published.Should().HaveCount(2);
        published.Select(e => e.BroadcasterId).Should().BeEquivalentTo([onboardedA, onboardedB]);
        published.Should().NotContain(e => e.BroadcasterId == notOnboarded);

        ChannelOnboardedEvent a = published.Single(e => e.BroadcasterId == onboardedA);
        a.TwitchChannelId.Should().Be("tw-a");
        a.Name.Should().Be("stoney");
    }

    [Fact]
    public async Task Backfill_publishes_nothing_when_no_channel_has_onboarded()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        db.Channels.Add(
            Channel(
                Guid.Parse("0192a000-0000-7000-8000-00000000d010"),
                "tw-x",
                "draft",
                isOnboarded: false
            )
        );
        await db.SaveChangesAsync();

        RecordingEventBus bus = new();
        OnboardedChannelSeedBackfillService sut = NewService(db, bus, new SharedFakeRunOnceGuard());

        await sut.StartAsync(CancellationToken.None);
        if (sut.ExecuteTask is not null)
            await sut.ExecuteTask;
        await sut.StopAsync(CancellationToken.None);

        bus.Published.OfType<ChannelOnboardedEvent>().Should().BeEmpty();
    }

    [Fact]
    public async Task Two_instances_over_one_database_backfill_each_channel_once()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        Guid channelId = Guid.Parse("0192a000-0000-7000-8000-00000000d020");
        db.Channels.Add(Channel(channelId, "tw-d", "once", isOnboarded: true));
        await db.SaveChangesAsync();

        SharedFakeRunOnceGuard sharedGuard = new();
        GatedEventBus bus = new();
        OnboardedChannelSeedBackfillService first = NewService(db, bus, sharedGuard);
        OnboardedChannelSeedBackfillService second = NewService(db, bus, sharedGuard);

        await first.StartAsync(CancellationToken.None);
        await bus.FirstPublishStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));

        // The first instance holds the lease and is mid-publish: the second one starts now and must stand down.
        await second.StartAsync(CancellationToken.None);
        if (second.ExecuteTask is not null)
            await second.ExecuteTask;

        bus.Release.SetResult();
        if (first.ExecuteTask is not null)
            await first.ExecuteTask;
        await first.StopAsync(CancellationToken.None);
        await second.StopAsync(CancellationToken.None);

        bus.Published.OfType<ChannelOnboardedEvent>()
            .Select(e => e.BroadcasterId)
            .Should()
            .Equal(channelId);
    }

    private static OnboardedChannelSeedBackfillService NewService(
        IApplicationDbContext db,
        IEventBus bus,
        IRunOnceGuard guard
    ) =>
        new(
            new SingleContextScopeFactory(db),
            bus,
            guard,
            NullLogger<OnboardedChannelSeedBackfillService>.Instance
        );

    /// <summary>An event bus whose publish waits for a release, so a test can overlap a second instance with it.</summary>
    private sealed class GatedEventBus : IEventBus
    {
        public List<IDomainEvent> Published { get; } = [];
        public TaskCompletionSource FirstPublishStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task PublishAsync<TEvent>(
            TEvent @event,
            CancellationToken cancellationToken = default
        )
            where TEvent : class, IDomainEvent
        {
            lock (Published)
                Published.Add(@event);
            FirstPublishStarted.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
        }

        public void PublishFireAndForget<TEvent>(TEvent @event)
            where TEvent : class, IDomainEvent
        {
            lock (Published)
                Published.Add(@event);
        }
    }

    private static Channel Channel(Guid id, string twitchId, string name, bool isOnboarded) =>
        new()
        {
            Id = id,
            OwnerUserId = Guid.NewGuid(),
            TwitchChannelId = twitchId,
            Name = name,
            NameNormalized = name,
            IsOnboarded = isOnboarded,
        };

    /// <summary>A scope factory whose every scope resolves the one shared test <see cref="AuthDbContext"/>.</summary>
    private sealed class SingleContextScopeFactory(IApplicationDbContext db) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new Scope(db);

        private sealed class Scope(IApplicationDbContext db) : IServiceScope, IServiceProvider
        {
            public IServiceProvider ServiceProvider => this;

            public object? GetService(Type serviceType) =>
                serviceType == typeof(IApplicationDbContext) ? db : null;

            public void Dispose() { }
        }
    }
}
