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
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Tells every open dashboard of the channel that Twitch changed its Guest Star session, a guest or the
/// settings, so the Guest Star page refetches instead of showing what it read before.
/// </summary>
public sealed class GuestStarBroadcastHandler(IDashboardNotifier notifier)
    : IEventHandler<GuestStarSessionBeganEvent>,
        IEventHandler<GuestStarSessionEndedEvent>,
        IEventHandler<GuestStarGuestUpdatedEvent>,
        IEventHandler<GuestStarSettingsUpdatedEvent>
{
    public const string Domain = "guest-star";

    public Task HandleAsync(GuestStarSessionBeganEvent @event, CancellationToken ct = default) =>
        NotifyAsync(@event.BroadcasterId, ct);

    public Task HandleAsync(GuestStarSessionEndedEvent @event, CancellationToken ct = default) =>
        NotifyAsync(@event.BroadcasterId, ct);

    public Task HandleAsync(GuestStarGuestUpdatedEvent @event, CancellationToken ct = default) =>
        NotifyAsync(@event.BroadcasterId, ct);

    public Task HandleAsync(GuestStarSettingsUpdatedEvent @event, CancellationToken ct = default) =>
        NotifyAsync(@event.BroadcasterId, ct);

    private Task NotifyAsync(Guid broadcasterId, CancellationToken ct)
    {
        if (broadcasterId == Guid.Empty)
            return Task.CompletedTask;

        string channel = broadcasterId.ToString();
        return notifier.SendConfigChangedAsync(channel, new(channel, Domain, null, "updated"), ct);
    }
}
