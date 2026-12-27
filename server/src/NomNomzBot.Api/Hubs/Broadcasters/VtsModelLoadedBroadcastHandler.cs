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

using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Vts.Events;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Another model has other hotkeys and expressions. A model load inside VTube Studio reaches the
/// dashboards as a status frame, which makes them read the lists again.
/// </summary>
public sealed class VtsModelLoadedBroadcastHandler : IEventHandler<VtsEventReceived>
{
    private const string ModelLoaded = "ModelLoadedEvent";

    private readonly IDashboardNotifier _notifier;

    public VtsModelLoadedBroadcastHandler(IDashboardNotifier notifier) => _notifier = notifier;

    public Task HandleAsync(VtsEventReceived @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty || @event.EventType != ModelLoaded)
            return Task.CompletedTask;

        return _notifier.SendVtsStatusAsync(
            @event.BroadcasterId.ToString(),
            new(@event.BroadcasterId.ToString(), "connected", @event.OccurredAt.ToString("O")),
            ct
        );
    }
}
