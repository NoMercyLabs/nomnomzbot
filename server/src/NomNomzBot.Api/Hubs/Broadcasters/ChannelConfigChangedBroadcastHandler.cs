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
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// The single broadcast handler for EVERY config-CRUD domain (E5): forwards <see cref="ChannelConfigChangedEvent"/>
/// to the dashboard as one generic hub push instead of a bespoke event/handler per domain. The receiving client
/// just refetches <c>Domain</c>'s query. Every channel that runs the changed config gets the push under its
/// own id, so a dashboard with a linked channel selected refetches too.
/// </summary>
public sealed class ChannelConfigChangedBroadcastHandler(
    IDashboardNotifier notifier,
    IApplicationDbContext db
) : IEventHandler<ChannelConfigChangedEvent>
{
    public async Task HandleAsync(ChannelConfigChangedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        List<Guid> channels = await ConfigOwner.ChannelsRunningAsync(db, @event.BroadcasterId, ct);
        foreach (string channel in channels.Select(id => id.ToString()))
            await notifier.SendConfigChangedAsync(
                channel,
                new(channel, @event.Domain, @event.EntityId, @event.Action),
                ct
            );
    }
}
