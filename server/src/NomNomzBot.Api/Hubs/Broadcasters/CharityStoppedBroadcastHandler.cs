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

/// <summary>
/// Puts the end of a charity campaign (<c>channel.charity_campaign.stop</c>) in the chat, live and in the history.
/// </summary>
public sealed class CharityStoppedBroadcastHandler(
    IDashboardNotifier notifier,
    IApplicationDbContext db
) : IEventHandler<CharityCampaignStoppedEvent>
{
    public Task HandleAsync(CharityCampaignStoppedEvent @event, CancellationToken ct = default) =>
        ChatEventPublisher.PublishAsync(
            db,
            notifier,
            @event,
            StoredChatEvents.CharityStop,
            new CharityAlertDto(@event.CharityName),
            ct
        );
}
