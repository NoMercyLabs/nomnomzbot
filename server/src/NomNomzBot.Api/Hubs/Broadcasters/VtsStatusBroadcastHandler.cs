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
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Vts.Events;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Forwards <see cref="VtsStatusChangedEvent"/> to the streamer's dashboards so the VTS page shows a
/// connect or failure live. A platform-level event (no channel) never reaches the hub.
/// </summary>
public sealed class VtsStatusBroadcastHandler(IDashboardNotifier notifier, IApplicationDbContext db)
    : IEventHandler<VtsStatusChangedEvent>
{
    public Task HandleAsync(VtsStatusChangedEvent @event, CancellationToken ct = default) =>
        StreamerDashboards.PushAsync(
            db,
            @event.BroadcasterId,
            channel =>
                notifier.SendVtsStatusAsync(
                    channel,
                    new(channel, @event.Status, @event.OccurredAt.ToString("O")),
                    ct
                ),
            ct
        );
}
