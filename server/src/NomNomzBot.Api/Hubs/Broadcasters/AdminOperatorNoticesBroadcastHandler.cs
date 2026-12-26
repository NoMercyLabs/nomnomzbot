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

using Microsoft.AspNetCore.SignalR;
using NomNomzBot.Api.Hubs.Clients;
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>Tells every open operator page that a notice to a channel was sent, read or taken back.</summary>
public sealed class AdminOperatorNoticesBroadcastHandler(IHubContext<AdminHub, IAdminClient> hub)
    : IEventHandler<OperatorNoticesChangedEvent>
{
    public Task HandleAsync(OperatorNoticesChangedEvent @event, CancellationToken ct = default) =>
        hub.Clients.All.ReceiveOperatorNoticesChanged(new { @event.Change, @event.BroadcasterId });
}
