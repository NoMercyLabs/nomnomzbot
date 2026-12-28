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
/// Another model has other hotkeys and expressions. A model load inside VTube Studio reaches the
/// streamer's dashboards as a status frame, which makes them read the lists again.
/// </summary>
public sealed class VtsModelLoadedBroadcastHandler(
    IDashboardNotifier notifier,
    IApplicationDbContext db
) : IEventHandler<VtsEventReceived>
{
    private const string ModelLoaded = "ModelLoadedEvent";

    public Task HandleAsync(VtsEventReceived @event, CancellationToken ct = default)
    {
        if (@event.EventType != ModelLoaded)
            return Task.CompletedTask;

        return StreamerDashboards.PushAsync(
            db,
            @event.BroadcasterId,
            channel =>
                notifier.SendVtsStatusAsync(
                    channel,
                    new(channel, "connected", @event.OccurredAt.ToString("O")),
                    ct
                ),
            ct
        );
    }
}
