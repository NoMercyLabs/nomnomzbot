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

using System.Text.Json;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.AutomationApi.Dtos;
using NomNomzBot.Application.AutomationApi.Services;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.AutomationApi.Stream;

/// <summary>
/// The event bridge (automation-api.md §3/D6): one typed bus handler per DESCRIBED domain event —
/// registered by the same DI scan that discovers descriptors, so an event without a descriptor has
/// no handler and can never leak. Fans the PII-safe projection out to the locally-connected sessions
/// that subscribed to the wire name, hold scope <c>events</c>, and belong to the event's tenant.
/// A dead socket never breaks the fan-out (or the publisher).
/// </summary>
public sealed class AutomationEventBridgeHandler<TEvent> : IEventHandler<TEvent>
    where TEvent : DomainEventBase
{
    private readonly IAutomationEventRegistry _events;
    private readonly IAutomationSessionRegistry _sessions;
    private readonly IAutomationTokenAuthenticator _authenticator;
    private readonly AutomationWireJson _wire;
    private readonly IApplicationDbContext _db;
    private readonly ILogger<AutomationEventBridgeHandler<TEvent>> _logger;

    public AutomationEventBridgeHandler(
        IAutomationEventRegistry events,
        IAutomationSessionRegistry sessions,
        IAutomationTokenAuthenticator authenticator,
        AutomationWireJson wire,
        IApplicationDbContext db,
        ILogger<AutomationEventBridgeHandler<TEvent>> logger
    )
    {
        _db = db;
        _events = events;
        _sessions = sessions;
        _authenticator = authenticator;
        _wire = wire;
        _logger = logger;
    }

    public async Task HandleAsync(TEvent @event, CancellationToken cancellationToken = default)
    {
        if (!_events.TryGet(@event.GetType(), out IAutomationEventDescriptor? descriptor))
            return; // default-deny — only described events exist on this surface

        List<AutomationSession> subscribers =
        [
            .. _sessions
                .SubscribersOf(descriptor.PublicName)
                .Where(session => session.Principal.Scopes.Contains("events")),
        ];
        if (subscribers.Count == 0)
            return;

        List<Guid> channels = descriptor.ReachesLinkedChannels switch
        {
            true => await ConfigOwner.ChannelsRunningAsync(
                _db,
                @event.BroadcasterId,
                cancellationToken
            ),
            false => [@event.BroadcasterId],
        };
        foreach (Guid channel in channels)
        {
            List<AutomationSession> targets =
            [
                .. subscribers.Where(session => session.Principal.BroadcasterId == channel),
            ];
            if (targets.Count > 0)
                await SendAsync(targets, channel, descriptor, @event, cancellationToken);
        }
    }

    private async Task SendAsync(
        List<AutomationSession> targets,
        Guid channel,
        IAutomationEventDescriptor descriptor,
        TEvent @event,
        CancellationToken cancellationToken
    )
    {
        string frame = JsonSerializer.Serialize(
            new AutomationEventFrame(
                "event",
                descriptor.PublicName,
                OwnedIdCodec.Encode(channel),
                @event.OccurredAt,
                descriptor.ProjectPayload(@event)
            ),
            _wire.Frames
        );

        foreach (AutomationSession session in targets)
        {
            try
            {
                if (await _authenticator.EndUnlessValidAsync(session, cancellationToken))
                    await session.SendAsync(frame, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(
                    ex,
                    "Automation stream send failed for session {Session} ({Event}); the socket loop will reap it.",
                    session.SessionId,
                    descriptor.PublicName
                );
            }
        }
    }
}
