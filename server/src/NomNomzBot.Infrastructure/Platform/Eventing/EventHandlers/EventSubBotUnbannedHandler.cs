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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Notifications.Services;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform.Eventing.EventHandlers;

/// <summary>
/// Twitch says the channel unbanned the bot, so its chat topics come back at once. A channel whose own sign-in is
/// gone gets no such event; there the regular reconcile finds the lifted ban.
/// </summary>
public sealed class EventSubBotUnbannedHandler(
    IApplicationDbContext db,
    ITwitchEventSubService eventSub,
    IActionRequiredChangeNotifier inbox
) : IEventHandler<UserUnbannedEvent>
{
    public async Task HandleAsync(
        UserUnbannedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        List<EventSubSubscription> banned = await BotChannelAccessRules
            .BanRows(db, @event.BroadcasterId)
            .ToListAsync(cancellationToken);
        List<EventSubSubscription> lifted =
        [
            .. banned.Where(row =>
                row.Condition.GetValueOrDefault("user_id") == @event.TargetUserId
            ),
        ];
        if (lifted.Count == 0)
            return;

        BotChannelAccessRules.LiftBan(lifted);
        await db.SaveChangesAsync(cancellationToken);
        inbox.NotifyChanged(@event.BroadcasterId);
        await eventSub.EnsureSubscribedAsync(
            @event.BroadcasterId,
            EventSubConditionBuilder.ChatReadEvents,
            cancellationToken
        );
    }
}
