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
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Commands.Events;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Chat.EventHandlers;

/// <summary>
/// Keeps what a command run did on the chat message that asked for it, so the chat history draws the same
/// command line as the live feed. A run with no asking message (a dashboard test fire) or a message that was
/// never stored (a held line) has no row to keep it on and is skipped.
/// </summary>
public sealed class CommandOutcomePersistenceHandler(IApplicationDbContext db)
    : IEventHandler<CommandExecutedEvent>
{
    public async Task HandleAsync(
        CommandExecutedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty || string.IsNullOrEmpty(@event.MessageId))
            return;

        ChatMessage? row = await db.ChatMessages.FirstOrDefaultAsync(
            message =>
                message.Id == @event.MessageId && message.BroadcasterId == @event.BroadcasterId,
            cancellationToken
        );
        if (row is null)
            return;

        row.CommandOutcomeJson = new StoredCommandRun(
            @event.CommandName,
            @event.Arguments,
            @event.Succeeded,
            @event.Outcome
        ).ToJson();
        await db.SaveChangesAsync(cancellationToken);
    }
}
