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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Economy.EventHandlers;

/// <summary>
/// Awards currency for each chat message when the channel has a <c>ChatMessage</c> earning rule enabled
/// (economy.md §3.3, EarningSource.ChatMessage). The earn is idempotent by <c>MessageId</c> converted to a
/// deterministic <see cref="Guid"/> — a duplicate EventSub delivery for the same message will be a no-op in the
/// ledger. Uses <see cref="IServiceScopeFactory"/> to create its own scope so the earning service's
/// <see cref="NomNomzBot.Application.Abstractions.Persistence.IApplicationDbContext"/> never contends with the
/// parallel <c>ChatMessagePersistenceHandler</c> that runs in the EventBus dispatch scope.
/// </summary>
public sealed class ChatEarningHandler(
    IServiceScopeFactory scopeFactory,
    IUserService userService,
    IChannelRegistry registry
) : IEventHandler<ChatMessageReceivedEvent>
{
    public async Task HandleAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty || string.IsNullOrEmpty(@event.UserId))
            return;

        // Bot-side standing (J.12): a muted/shadowbanned chatter earns nothing.
        if (
            registry
                .Get(@event.BroadcasterId)
                ?.ModerationStandingFor(@event.Provider, @event.UserId)
            is not null
        )
            return;

        // Resolve or create the viewer's internal User row — uses its own DB scope internally. The
        // event's Provider keys the identity namespace, so a YouTube chatter mints a youtube identity.
        Result<UserDto> userResult = await userService.GetOrCreateAsync(
            @event.UserId,
            @event.UserLogin,
            @event.UserDisplayName,
            @event.Provider,
            cancellationToken
        );
        if (userResult.IsFailure || !Guid.TryParse(userResult.Value.Id, out Guid viewerUserId))
            return;

        // Derive a stable Guid from the MessageId so the earn is idempotent.
        Guid? eventId = Guid.TryParse(@event.MessageId, out Guid parsed) ? parsed : null;

        // An earning rule's MinRoleLevel is a rung of the shared role ladder, so the chatter is put on that ladder.
        int roleLevel = RoleOf(@event).ToLevelValue();

        // Dedicated scope so CurrencyEarningService.IApplicationDbContext never races with
        // ChatMessagePersistenceHandler which holds the EventBus dispatch scope's DbContext.
        await using AsyncServiceScope scope = scopeFactory.CreateAsyncScope();
        ICurrencyEarningService earning =
            scope.ServiceProvider.GetRequiredService<ICurrencyEarningService>();

        await earning.ApplyEarningAsync(
            @event.BroadcasterId,
            new(viewerUserId, "ChatMessage", 1, eventId, roleLevel, Context: null),
            cancellationToken
        );
    }

    private static PermissionLevel RoleOf(ChatMessageReceivedEvent @event) =>
        @event switch
        {
            { IsBroadcaster: true } => PermissionLevel.Broadcaster,
            { IsModerator: true } => PermissionLevel.Moderator,
            { IsArtist: true } => PermissionLevel.Artist,
            { IsVip: true } => PermissionLevel.Vip,
            { IsSubscriber: true } => PermissionLevel.Subscriber,
            _ => PermissionLevel.Everyone,
        };
}
