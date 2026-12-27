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

using NomNomzBot.Application.AdScheduler;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Rewards.Events;
using NomNomzBot.Domain.Stream.AdScheduler;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Stream.EventHandlers;

/// <summary>
/// Feeds the <see cref="IChannelActivitySignal"/> from chat and from the moments that hold an ad back: a raid, a
/// hype train, a burst of gifted subs and a reached goal. The ad scheduler reads the signal; this class decides nothing.
/// </summary>
public sealed class ChannelActivityHandler
    : IEventHandler<ChatMessageReceivedEvent>,
        IEventHandler<RaidEvent>,
        IEventHandler<HypeTrainBeganEvent>,
        IEventHandler<HypeTrainProgressEvent>,
        IEventHandler<GoalEndedEvent>,
        IEventHandler<GiftSubscriptionEvent>,
        IEventHandler<AdScheduleUpdatedEvent>,
        IEventHandler<ChannelOfflineEvent>
{
    /// <summary>A gift of this many subs or more counts as a burst.</summary>
    internal const int SubBurstGiftCount = 5;

    private readonly IChannelActivitySignal _signal;

    public ChannelActivityHandler(IChannelActivitySignal signal)
    {
        _signal = signal;
    }

    public Task HandleAsync(ChatMessageReceivedEvent @event, CancellationToken ct = default)
    {
        _signal.RecordChat(@event.BroadcasterId, @event.UserId, @event.OccurredAt);
        return Task.CompletedTask;
    }

    public Task HandleAsync(RaidEvent @event, CancellationToken ct = default) =>
        Hold(@event.BroadcasterId, AdHoldOffKind.Raid, @event.OccurredAt);

    public Task HandleAsync(HypeTrainBeganEvent @event, CancellationToken ct = default) =>
        Hold(@event.BroadcasterId, AdHoldOffKind.HypeTrain, @event.OccurredAt);

    public Task HandleAsync(HypeTrainProgressEvent @event, CancellationToken ct = default) =>
        Hold(@event.BroadcasterId, AdHoldOffKind.HypeTrain, @event.OccurredAt);

    public Task HandleAsync(GoalEndedEvent @event, CancellationToken ct = default) =>
        HoldWhen(@event.IsAchieved, @event.BroadcasterId, AdHoldOffKind.Goal, @event.OccurredAt);

    public Task HandleAsync(GiftSubscriptionEvent @event, CancellationToken ct = default) =>
        HoldWhen(
            @event.GiftCount >= SubBurstGiftCount,
            @event.BroadcasterId,
            AdHoldOffKind.SubBurst,
            @event.OccurredAt
        );

    /// <summary>The ad warner already reads the schedule once a minute; the dashboard shows its next ad from here.</summary>
    public Task HandleAsync(AdScheduleUpdatedEvent @event, CancellationToken ct = default)
    {
        _signal.RecordNextAd(@event.BroadcasterId, @event.NextAdAt);
        return Task.CompletedTask;
    }

    /// <summary>The ad planned for a Twitch stream that ended will not run. Only Twitch has an ad schedule.</summary>
    public Task HandleAsync(ChannelOfflineEvent @event, CancellationToken ct = default)
    {
        if (@event.Provider == AuthEnums.Platform.Twitch)
            _signal.RecordNextAd(@event.BroadcasterId, null);

        return Task.CompletedTask;
    }

    private Task Hold(Guid broadcasterId, AdHoldOffKind kind, DateTimeOffset at) =>
        HoldWhen(true, broadcasterId, kind, at);

    private Task HoldWhen(bool applies, Guid broadcasterId, AdHoldOffKind kind, DateTimeOffset at)
    {
        if (applies)
            _signal.RecordEvent(broadcasterId, kind, at);

        return Task.CompletedTask;
    }
}
