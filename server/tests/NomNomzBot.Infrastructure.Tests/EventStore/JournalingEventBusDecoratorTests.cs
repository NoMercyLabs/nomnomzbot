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
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.EventStore;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.EventStore;

/// <summary>
/// Behavior tests for the journaling decorator: every publish is captured to the journal, the post-commit hook
/// fires for the committed row (and only after a successful commit, never when capture fails), and the wrapped
/// bus still delivers the event. Asserts the journaled row, the hook's recorded row, and inner delegation.
/// </summary>
public sealed class JournalingEventBusDecoratorTests
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero));

    private sealed class CapturableEvent : DomainEventBase
    {
        public string Note { get; init; } = string.Empty;
    }

    /// <summary>Records every event delegated to it so the test can assert the wrapped bus still ran.</summary>
    private sealed class RecordingInnerBus : IEventBus
    {
        private readonly RecordingPostCommitHook? _hook;

        public RecordingInnerBus(RecordingPostCommitHook? hook = null) => _hook = hook;

        public List<IDomainEvent> Delivered { get; } = [];

        public List<int> HookCountsAtDelivery { get; } = [];

        public Task PublishAsync<TEvent>(TEvent @event, CancellationToken ct = default)
            where TEvent : class, IDomainEvent
        {
            Delivered.Add(@event);
            if (_hook is not null)
                HookCountsAtDelivery.Add(_hook.Committed.Count);
            return Task.CompletedTask;
        }

        public void PublishFireAndForget<TEvent>(TEvent @event)
            where TEvent : class, IDomainEvent => Delivered.Add(@event);
    }

    [Fact]
    public async Task Chat_moderation_handlers_complete_before_post_commit_outputs()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        RecordingPostCommitHook hook = new();
        RecordingInnerBus inner = new(hook);
        await using ServiceProvider provider = BuildProvider(database, hook);
        JournalingEventBusDecorator decorator = new(
            inner,
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            provider,
            NullLogger<JournalingEventBusDecorator>.Instance
        );
        ChatMessageReceivedEvent chat = new()
        {
            BroadcasterId = Guid.NewGuid(),
            MessageId = "chat-1",
            TwitchBroadcasterId = "channel-1",
            UserId = "viewer-1",
            UserDisplayName = "Viewer",
            UserLogin = "viewer",
            Message = "held words",
            Fragments = [],
            Badges = [],
            IsSubscriber = false,
            IsVip = false,
            IsModerator = false,
            IsBroadcaster = false,
        };

        await decorator.PublishAsync(chat);

        inner.Delivered.Should().ContainSingle().Which.Should().BeSameAs(chat);
        inner.HookCountsAtDelivery.Should().ContainSingle().Which.Should().Be(0);
        hook.Committed.Should().ContainSingle().Which.EventId.Should().Be(chat.EventId);
    }

    /// <summary>An IEventJournal whose append always fails — drives the capture-failure (best-effort) path.</summary>
    private sealed class FailingEventJournal : IEventJournal
    {
        public Task<Result<EventRecord>> AppendAsync(
            AppendEventRequest request,
            CancellationToken cancellationToken = default
        ) => Task.FromResult(Result.Failure<EventRecord>("append failed", "JOURNAL_DOWN"));

        public Task<Result<IReadOnlyList<EventRecord>>> AppendBatchAsync(
            IReadOnlyList<AppendEventRequest> requests,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<EventRecord>>> ReadStreamAsync(
            Guid? broadcasterId,
            long afterPosition,
            int limit,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<IReadOnlyList<EventRecord>>> ReadAllAsync(
            long afterId,
            int limit,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<EventRecord>> GetByEventIdAsync(
            Guid eventId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<IReadOnlySet<Guid>>> GetExistingEventIdsAsync(
            IReadOnlyCollection<Guid> candidateEventIds,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<long>> GetHeadPositionAsync(
            Guid? broadcasterId,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<Result<PagedList<EventRecord>>> QueryAsync(
            EventJournalQuery query,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();
    }

    // A provider whose scope yields the real journal-backed subscriber over a shared SQLite db, plus the hook.
    private static ServiceProvider BuildProvider(
        SqliteTestDatabase database,
        RecordingPostCommitHook hook,
        IEventJournal? journal = null
    )
    {
        ServiceCollection services = new();
        services.AddScoped<IApplicationDbContext>(_ => database.NewContext());
        services.AddScoped<IUnitOfWork>(sp => new EventStoreTestUnitOfWork(
            (EventStoreTestDbContext)sp.GetRequiredService<IApplicationDbContext>()
        ));
        services.AddScoped<ITenantSequenceAllocator>(sp => new TenantSequenceAllocator(
            sp.GetRequiredService<IApplicationDbContext>()
        ));
        services.AddSingleton<IEventUpcasterRegistry>(new EventUpcasterRegistry([]));
        services.AddSingleton<TimeProvider>(Clock);
        if (journal is not null)
            services.AddScoped<IEventJournal>(_ => journal);
        else
            services.AddScoped<IEventJournal>(sp => new EventJournalService(
                sp.GetRequiredService<IApplicationDbContext>(),
                sp.GetRequiredService<ITenantSequenceAllocator>(),
                sp.GetRequiredService<IUnitOfWork>(),
                sp.GetRequiredService<TimeProvider>(),
                new PassthroughEventPayloadProtector(),
                Substitute.For<ICurrentUserService>()
            ));
        services.AddScoped<IEventStoreSubscriber>(sp => new EventStoreSubscriber(
            sp.GetRequiredService<IEventJournal>(),
            sp.GetRequiredService<IEventUpcasterRegistry>()
        ));
        services.AddScoped<IJournalPostCommitHook>(_ => hook);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Publish_CapturesToJournal_FiresHook_AndDelegatesToInnerBus()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        RecordingPostCommitHook hook = new();
        RecordingInnerBus inner = new();

        await using ServiceProvider provider = BuildProvider(database, hook);
        JournalingEventBusDecorator decorator = new(
            inner,
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            provider,
            NullLogger<JournalingEventBusDecorator>.Instance
        );

        Guid tenant = Guid.NewGuid();
        CapturableEvent @event = new() { BroadcasterId = tenant, Note = "hello" };

        await decorator.PublishAsync(@event);

        // 1. The hook fired for exactly the committed row (after a successful append).
        hook.Committed.Should().ContainSingle();
        EventRecord committed = hook.Committed.Single();
        committed.EventId.Should().Be(@event.EventId);
        committed.EventType.Should().Be(nameof(CapturableEvent));
        committed.BroadcasterId.Should().Be(tenant);
        committed.StreamPosition.Should().Be(1);
        committed.Source.Should().Be("domain");

        // 2. The row is actually durable in the journal.
        await using EventStoreTestDbContext verify = database.NewContext();
        EventJournalService journal = new(
            verify,
            new TenantSequenceAllocator(verify),
            new EventStoreTestUnitOfWork(verify),
            Clock,
            new PassthroughEventPayloadProtector(),
            Substitute.For<ICurrentUserService>()
        );
        Result<EventRecord> stored = await journal.GetByEventIdAsync(@event.EventId);
        stored.IsSuccess.Should().BeTrue();
        stored.Value.Note().Should().Be("hello");

        // 3. The wrapped bus still delivered the event to live handlers.
        inner.Delivered.Should().ContainSingle().Which.Should().BeSameAs(@event);
    }

    [Theory]
    [InlineData("InputVolumeMeters", false)]
    [InlineData("CurrentProgramSceneChanged", true)]
    public async Task Publish_ObsEvent_StoresEverythingExceptAudioMeters_AndStillDeliversLive(
        string obsEventType,
        bool stored
    )
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        RecordingPostCommitHook hook = new();
        RecordingInnerBus inner = new();
        await using ServiceProvider provider = BuildProvider(database, hook);
        JournalingEventBusDecorator decorator = new(
            inner,
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            provider,
            NullLogger<JournalingEventBusDecorator>.Instance
        );
        ObsEventReceivedEvent @event = new()
        {
            BroadcasterId = Guid.NewGuid(),
            ObsEventType = obsEventType,
            DataJson = "{}",
        };

        await decorator.PublishAsync(@event);

        await using EventStoreTestDbContext verify = database.NewContext();
        verify.EventJournals.Count().Should().Be(stored ? 1 : 0);
        // The overlay feed and outbound webhooks hang off the hook, so it fires either way.
        EventRecord seen = hook.Committed.Should().ContainSingle().Which;
        seen.EventType.Should().Be(nameof(ObsEventReceivedEvent));
        seen.PayloadJson.Should().Contain(obsEventType);
        inner.Delivered.Should().ContainSingle().Which.Should().BeSameAs(@event);
    }

    [Fact]
    public async Task Publish_SongChangeForecast_SkipsJournalAndHooks_ButStillDeliversLive()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        RecordingPostCommitHook hook = new();
        RecordingInnerBus inner = new();
        await using ServiceProvider provider = BuildProvider(database, hook);
        JournalingEventBusDecorator decorator = new(
            inner,
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            provider,
            NullLogger<JournalingEventBusDecorator>.Instance
        );
        SongChangeForecastEvent @event = new()
        {
            BroadcasterId = Guid.NewGuid(),
            TrackName = "Song B",
            Provider = "spotify",
            TrackUri = "spotify:track:b",
            DurationMs = 180_000,
        };

        await decorator.PublishAsync(@event);

        await using EventStoreTestDbContext verify = database.NewContext();
        verify.EventJournals.Count().Should().Be(0);
        hook.Committed.Should().BeEmpty();
        inner.Delivered.Should().ContainSingle().Which.Should().BeSameAs(@event);
    }

    [Fact]
    public async Task Publish_WhenCaptureFails_HookDoesNotFire_ButInnerBusStillDelivers()
    {
        using SqliteTestDatabase database = SqliteTestDatabase.Open();
        RecordingPostCommitHook hook = new();
        RecordingInnerBus inner = new();

        await using ServiceProvider provider = BuildProvider(
            database,
            hook,
            new FailingEventJournal()
        );
        JournalingEventBusDecorator decorator = new(
            inner,
            new DetachedWork(NullLogger<DetachedWork>.Instance),
            provider,
            NullLogger<JournalingEventBusDecorator>.Instance
        );

        // The journal append fails → there is no committed row → no post-commit hook may fire.
        CapturableEvent @event = new() { BroadcasterId = Guid.NewGuid() };

        await decorator.PublishAsync(@event);

        hook.Committed.Should().BeEmpty("a hook must not fire when no journal row committed");
        inner
            .Delivered.Should()
            .ContainSingle(
                "the journal is best-effort: live delivery proceeds even if capture failed"
            );
    }
}

file static class CapturableEventRecordExtensions
{
    // Reads the serialized "Note" back out of the journaled payload, proving the event body round-tripped.
    public static string? Note(this EventRecord record) =>
        Newtonsoft.Json.Linq.JObject.Parse(record.PayloadJson).Value<string>("Note");
}
