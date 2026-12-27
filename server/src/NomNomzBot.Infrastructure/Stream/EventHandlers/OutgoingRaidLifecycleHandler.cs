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

using NomNomzBot.Application.Raids;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Stream.EventHandlers;

/// <summary>
/// Tells <see cref="IOutgoingRaidStreamGate"/> when a raid out of the channel starts and when it is cancelled.
/// A start comes from the bot's own <c>start_raid</c> step (<see cref="RaidSentEvent"/>) or from Twitch
/// (<c>channel.moderate</c> raid, <see cref="OutgoingRaidStartedEvent"/>); a cancel is the <c>unraid</c> action.
/// Runs before the other handlers, so the one that tells the dashboard reads the new state.
/// </summary>
public sealed class OutgoingRaidLifecycleHandler(IOutgoingRaidStreamGate gate)
    : IEventHandler<RaidSentEvent>,
        IEventHandler<OutgoingRaidStartedEvent>,
        IEventHandler<ModerationActionTakenEvent>,
        IOrderedEventHandler
{
    /// <summary>The <c>channel.moderate</c> action for a cancelled raid.</summary>
    public const string UnraidAction = "unraid";

    public int Order => -100;

    public Task HandleAsync(RaidSentEvent @event, CancellationToken ct = default)
    {
        gate.RaidStarted(@event.BroadcasterId, new(@event.ToUserId, @event.ToDisplayName));
        return Task.CompletedTask;
    }

    public Task HandleAsync(OutgoingRaidStartedEvent @event, CancellationToken ct = default)
    {
        gate.RaidStarted(
            @event.BroadcasterId,
            new(@event.ToUserId, @event.ToDisplayName, @event.ViewerCount)
        );
        return Task.CompletedTask;
    }

    public Task HandleAsync(ModerationActionTakenEvent @event, CancellationToken ct = default)
    {
        if (@event.ActionType == UnraidAction)
            gate.RaidCancelled(@event.BroadcasterId, @event.TargetUserId);
        return Task.CompletedTask;
    }
}
