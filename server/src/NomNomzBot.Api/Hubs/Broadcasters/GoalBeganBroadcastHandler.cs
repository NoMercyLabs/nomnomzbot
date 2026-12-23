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

using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Community.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>Puts the start of a creator goal (<c>channel.goal.begin</c>) in the chat, live and in the history.</summary>
public sealed class GoalBeganBroadcastHandler(IDashboardNotifier notifier, IApplicationDbContext db)
    : IEventHandler<GoalBeganEvent>
{
    public Task HandleAsync(GoalBeganEvent @event, CancellationToken ct = default) =>
        ChatEventPublisher.PublishAsync(
            db,
            notifier,
            @event,
            StoredChatEvents.GoalBegin,
            new GoalAlertDto(
                @event.Description,
                @event.Type,
                @event.CurrentAmount,
                @event.TargetAmount
            ),
            ct
        );
}
