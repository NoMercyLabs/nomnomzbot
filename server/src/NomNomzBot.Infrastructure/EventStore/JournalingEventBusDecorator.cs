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
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.EventStore;

/// <summary>
/// Makes the event store a durable subscriber to the bus. On every publish it FIRST captures the event to the
/// journal (in a fresh scope, mirroring how <c>EventBus</c> resolves scoped handlers), THEN invokes every
/// registered <see cref="IJournalPostCommitHook"/> for the committed row (failures isolated and logged), then
/// delegates to the wrapped bus. Chat-message hooks run after live handlers so local hold rules have recorded
/// their queue rows before public journal outputs are sent. This is the single post-commit seam.
/// <para>
/// Capture failures do not throw: the journal is best-effort relative to live delivery (the event still reaches
/// handlers). When capture fails there is no committed row, so no post-commit hook runs.
/// </para>
/// <para>
/// A <see cref="SongChangeForecastEvent"/> is a prediction, not a fact: it skips the journal and the hooks and
/// goes only to its live listeners. The confirmed playback change is what gets recorded.
/// </para>
/// </summary>
public sealed class JournalingEventBusDecorator : IEventBus
{
    private readonly IEventBus _inner;
    private readonly DetachedWork _detached;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<JournalingEventBusDecorator> _logger;

    public JournalingEventBusDecorator(
        IEventBus inner,
        DetachedWork detached,
        IServiceProvider serviceProvider,
        ILogger<JournalingEventBusDecorator> logger
    )
    {
        _inner = inner;
        _detached = detached;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public async Task PublishAsync<TEvent>(
        TEvent @event,
        CancellationToken cancellationToken = default
    )
        where TEvent : class, IDomainEvent
    {
        if (@event is SongChangeForecastEvent)
        {
            await _inner.PublishAsync(@event, cancellationToken);
            return;
        }

        JournalActor? actor = ReadActor(@event);
        if (@event is ChatMessageReceivedEvent)
        {
            await PublishChatAsync(@event, actor, cancellationToken);
            return;
        }

        await CaptureAndFireHooksAsync(@event, actor, cancellationToken);
        await _inner.PublishAsync(@event, cancellationToken);
    }

    public void PublishFireAndForget<TEvent>(TEvent @event)
        where TEvent : class, IDomainEvent
    {
        if (@event is SongChangeForecastEvent)
        {
            _inner.PublishFireAndForget(@event);
            return;
        }

        // The actor is read here, on the publishing flow, before the work moves to another task.
        JournalActor? actor = ReadActor(@event);
        if (@event is ChatMessageReceivedEvent)
        {
            _detached.Run(stopping => PublishChatAsync(@event, actor, stopping));
            return;
        }

        _detached.Run(stopping => CaptureAndFireHooksAsync(@event, actor, stopping));
        _inner.PublishFireAndForget(@event);
    }

    private JournalActor? ReadActor<TEvent>(TEvent @event)
        where TEvent : class, IDomainEvent =>
        (@event is IActorAttributedEvent) switch
        {
            true => _serviceProvider.GetService<IJournalActorAccessor>()?.Current,
            false => null,
        };

    private async Task PublishChatAsync<TEvent>(
        TEvent @event,
        JournalActor? actor,
        CancellationToken cancellationToken
    )
        where TEvent : class, IDomainEvent
    {
        EventRecord? committed = await CaptureAsync(@event, actor, cancellationToken);
        try
        {
            await _inner.PublishAsync(@event, cancellationToken);
        }
        finally
        {
            if (committed is not null)
                await FireHooksAsync(committed, cancellationToken);
        }
    }

    private async Task CaptureAndFireHooksAsync<TEvent>(
        TEvent @event,
        JournalActor? actor,
        CancellationToken cancellationToken
    )
        where TEvent : class, IDomainEvent
    {
        EventRecord? committed = await CaptureAsync(@event, actor, cancellationToken);
        if (committed is not null)
            await FireHooksAsync(committed, cancellationToken);
    }

    private async Task<EventRecord?> CaptureAsync<TEvent>(
        TEvent @event,
        JournalActor? actor,
        CancellationToken cancellationToken
    )
        where TEvent : class, IDomainEvent
    {
        // A scope so the scoped store services (DbContext-backed subscriber, hooks) resolve correctly, exactly
        // as EventBus opens a scope to resolve scoped handlers.
        await using AsyncServiceScope scope = _serviceProvider.CreateAsyncScope();

        EventRecord committed;
        try
        {
            IEventStoreSubscriber subscriber =
                scope.ServiceProvider.GetRequiredService<IEventStoreSubscriber>();
            Result<EventRecord> capture = await subscriber.CaptureAsync(
                @event,
                actor,
                cancellationToken
            );
            if (capture.IsFailure)
            {
                _logger.LogError(
                    "Journal capture failed for {EventType} ({EventId}): {Error}",
                    typeof(TEvent).Name,
                    @event.EventId,
                    capture.ErrorMessage
                );
                return null;
            }

            committed = capture.Value;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Journal capture threw for {EventType} ({EventId})",
                typeof(TEvent).Name,
                @event.EventId
            );
            return null;
        }

        return committed;
    }

    private async Task FireHooksAsync(EventRecord committed, CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = _serviceProvider.CreateAsyncScope();
        await InvokeHooksAsync(scope.ServiceProvider, committed, cancellationToken);
    }

    private async Task InvokeHooksAsync(
        IServiceProvider scopedProvider,
        EventRecord committed,
        CancellationToken cancellationToken
    )
    {
        IEnumerable<IJournalPostCommitHook> hooks =
            scopedProvider.GetServices<IJournalPostCommitHook>();

        foreach (IJournalPostCommitHook hook in hooks)
        {
            try
            {
                Result result = await hook.OnCommittedAsync(committed, cancellationToken);
                if (result.IsFailure)
                    _logger.LogError(
                        "Post-commit hook {Hook} failed for {EventId}: {Error}",
                        hook.GetType().Name,
                        committed.EventId,
                        result.ErrorMessage
                    );
            }
            catch (Exception ex)
            {
                // Isolation: a faulting hook never rolls back the commit or blocks the others / delegation.
                _logger.LogError(
                    ex,
                    "Post-commit hook {Hook} threw for {EventId}",
                    hook.GetType().Name,
                    committed.EventId
                );
            }
        }
    }
}
