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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Obs.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Forwards <see cref="ObsBridgeStateChangedEvent"/> — raised by the bridge registry on every browser-source
/// join/leave/leader move — to the streamer's dashboards, so the OBS page's bridge indicator reflects
/// connect/disconnect live instead of only on a manual refresh. A platform-level event (no channel) never
/// reaches the hub.
/// </summary>
public sealed class ObsBridgeStateBroadcastHandler(
    IDashboardNotifier notifier,
    IApplicationDbContext db
) : IEventHandler<ObsBridgeStateChangedEvent>
{
    public Task HandleAsync(ObsBridgeStateChangedEvent @event, CancellationToken ct = default) =>
        StreamerDashboards.PushAsync(
            db,
            @event.BroadcasterId,
            channel =>
                notifier.SendObsBridgeStateAsync(
                    channel,
                    new(
                        channel,
                        @event.InstanceCount,
                        @event.HasLeader,
                        @event.OccurredAt.ToString("O")
                    ),
                    ct
                ),
            ct
        );
}
