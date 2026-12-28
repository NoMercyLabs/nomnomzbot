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
/// Tells the streamer's dashboards that the direct OBS link closed, so the OBS page reads the connection again
/// instead of showing the last known state. An event without a channel never reaches the hub.
/// </summary>
public sealed class ObsConnectionLostBroadcastHandler(
    IDashboardNotifier notifier,
    IApplicationDbContext db
) : IEventHandler<ObsConnectionLostEvent>
{
    public Task HandleAsync(ObsConnectionLostEvent @event, CancellationToken ct = default) =>
        StreamerDashboards.PushAsync(
            db,
            @event.BroadcasterId,
            channel =>
                notifier.SendObsLiveStateAsync(
                    channel,
                    new(
                        channel,
                        Streaming: false,
                        Recording: false,
                        @event.OccurredAt.ToString("O")
                    ),
                    ct
                ),
            ct
        );
}
