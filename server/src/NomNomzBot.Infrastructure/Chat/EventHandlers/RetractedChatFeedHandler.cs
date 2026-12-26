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

using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Chat.EventHandlers;

/// <summary>
/// Feeds <see cref="IRetractedChatRegistry"/> from the platform's removal notices, so a chat line that reaches the
/// overlay path after its own removal is dropped there. Records only; never acts outward.
/// </summary>
public sealed class RetractedChatFeedHandler(IRetractedChatRegistry registry)
    : IEventHandler<ChatMessageDeletedEvent>,
        IEventHandler<ChatUserMessagesClearedEvent>,
        IEventHandler<UserBannedEvent>,
        IEventHandler<UserTimedOutEvent>,
        IEventHandler<ChatClearedEvent>,
        IOnboardingExemptHandler
{
    public Task HandleAsync(
        ChatMessageDeletedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        registry.RetractMessage(@event.BroadcasterId, @event.MessageId);
        return Task.CompletedTask;
    }

    public Task HandleAsync(
        ChatUserMessagesClearedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        registry.RetractUser(@event.BroadcasterId, @event.Provider, @event.TargetUserId);
        return Task.CompletedTask;
    }

    public Task HandleAsync(UserBannedEvent @event, CancellationToken cancellationToken = default)
    {
        registry.RetractUser(@event.BroadcasterId, @event.Provider, @event.TargetUserId);
        return Task.CompletedTask;
    }

    public Task HandleAsync(UserTimedOutEvent @event, CancellationToken cancellationToken = default)
    {
        registry.RetractUser(@event.BroadcasterId, @event.Provider, @event.TargetUserId);
        return Task.CompletedTask;
    }

    public Task HandleAsync(ChatClearedEvent @event, CancellationToken cancellationToken = default)
    {
        registry.RetractAll(@event.BroadcasterId);
        return Task.CompletedTask;
    }
}
