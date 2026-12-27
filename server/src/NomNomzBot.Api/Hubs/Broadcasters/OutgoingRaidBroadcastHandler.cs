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

using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Stream.EventHandlers;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Tells the channel's open dashboards that the outgoing raid started, was cancelled or left. The raid handlers
/// of the bot run first (<see cref="OutgoingRaidLifecycleHandler"/>), so the feed reads the new state.
/// </summary>
public sealed class OutgoingRaidBroadcastHandler(OutgoingRaidFeed feed)
    : IEventHandler<RaidSentEvent>,
        IEventHandler<OutgoingRaidStartedEvent>,
        IEventHandler<OutgoingRaidEvent>,
        IEventHandler<ModerationActionTakenEvent>
{
    public Task HandleAsync(RaidSentEvent @event, CancellationToken ct = default) =>
        feed.PushAsync(@event.BroadcasterId, ct);

    public Task HandleAsync(OutgoingRaidStartedEvent @event, CancellationToken ct = default) =>
        feed.PushAsync(@event.BroadcasterId, ct);

    public Task HandleAsync(OutgoingRaidEvent @event, CancellationToken ct = default) =>
        feed.PushAsync(@event.BroadcasterId, ct);

    public Task HandleAsync(ModerationActionTakenEvent @event, CancellationToken ct = default) =>
        @event.ActionType switch
        {
            OutgoingRaidLifecycleHandler.UnraidAction => feed.PushAsync(@event.BroadcasterId, ct),
            _ => Task.CompletedTask,
        };
}
