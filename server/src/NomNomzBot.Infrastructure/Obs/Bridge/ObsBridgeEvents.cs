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

using Microsoft.Extensions.Logging;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Obs.Bridge;

/// <summary>
/// The OBS and VTS events a bridge forwards, published in order per channel and app. The hub call that brings an event
/// in does not wait for its handlers: a bridge's calls run one at a time, so the answer to a command such a handler
/// sends would stay behind the event and never arrive in time.
/// </summary>
public sealed class ObsBridgeEvents(
    IEventBus eventBus,
    DetachedWork detached,
    ILogger<ObsBridgeEvents> logger
)
{
    private readonly OrderedWork _work = new(logger, detached);

    public void Publish<TEvent>(TEvent @event)
        where TEvent : class, IDomainEvent =>
        _work.Enqueue(
            $"{typeof(TEvent).Name}:{@event.BroadcasterId}",
            () => eventBus.PublishAsync(@event)
        );
}
