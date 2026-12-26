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
using NomNomzBot.Domain.Identity.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Platform.Eventing.EventHandlers;

/// <summary>An own bot that joins or leaves a channel changes who reads its chat, right away.</summary>
public sealed class ChatReaderOnOwnBotChangeHandler(ChannelChatReader reader)
    : IEventHandler<BotAccountAuthorizedEvent>,
        IEventHandler<BotAccountDisconnectedEvent>
{
    public Task HandleAsync(
        BotAccountAuthorizedEvent @event,
        CancellationToken cancellationToken = default
    ) => FollowAsync(@event.BroadcasterId, cancellationToken);

    public Task HandleAsync(
        BotAccountDisconnectedEvent @event,
        CancellationToken cancellationToken = default
    ) => FollowAsync(@event.BroadcasterId, cancellationToken);

    /// <summary>The shared bot's own sign-in carries no channel; the regular sync covers that one.</summary>
    private async Task FollowAsync(Guid broadcasterId, CancellationToken cancellationToken)
    {
        if (broadcasterId != Guid.Empty)
            await reader.FollowVoiceAsync(broadcasterId, cancellationToken);
    }
}
