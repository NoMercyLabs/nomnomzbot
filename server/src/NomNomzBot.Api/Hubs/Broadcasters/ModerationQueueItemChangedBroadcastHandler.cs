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

using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>
/// Pushes every review-queue change to the channel's moderators in the shape the queue endpoint returns, so the
/// chat feed shows a held item at once and updates it in place when anyone resolves it.
/// </summary>
public sealed class ModerationQueueItemChangedBroadcastHandler(IDashboardNotifier notifier)
    : IEventHandler<ModerationQueueItemChangedEvent>
{
    public const string Method = "moderation_queue_item";

    public Task HandleAsync(ModerationQueueItemChangedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return Task.CompletedTask;

        return notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            Method,
            new ModerationQueueItemDto(
                @event.ItemId,
                @event.Source,
                @event.Status,
                @event.TargetTwitchUserId,
                @event.TargetUsername,
                @event.Message,
                @event.Category,
                @event.HeldAt,
                @event.ResolvedAt,
                @event.ResolvedByName,
                @event.ResolutionAction,
                @event.RemovedFromChat
            ),
            ct
        );
    }
}
