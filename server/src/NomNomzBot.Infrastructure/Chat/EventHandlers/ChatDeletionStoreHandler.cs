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
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Chat.EventHandlers;

/// <summary>
/// Mirrors Twitch chat deletions into the stored history: a chat clear, a single message delete and a per-user purge
/// each soft-delete the matching <see cref="ChatMessage"/> rows (<c>DeletedAt</c> + <c>UpdatedAt</c> = now). A row that
/// is already deleted keeps its first <c>DeletedAt</c>. A clear and a purge reach only messages created inside the
/// <c>LiveChatWindow</c> before the event. An end-of-stream cleanup (<see cref="StreamEndChatClear"/>) marks
/// nothing. Every query is scoped to the event's broadcaster.
/// </summary>
public sealed class ChatDeletionStoreHandler(IApplicationDbContext db, TimeProvider time)
    : IEventHandler<ChatClearedEvent>,
        IEventHandler<ChatMessageDeletedEvent>,
        IEventHandler<ChatUserMessagesClearedEvent>
{
    // A clear or purge only empties the live chat view; older stored history stays.
    private static readonly TimeSpan LiveChatWindow = TimeSpan.FromMinutes(60);

    public async Task HandleAsync(
        ChatClearedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        if (
            await StreamEndChatClear.IsCleanupAsync(
                db,
                @event.BroadcasterId,
                @event.OccurredAt,
                cancellationToken
            )
        )
            return;

        DateTime windowStart = WindowStart(@event.OccurredAt);
        await MarkDeletedAsync(
            m => m.BroadcasterId == @event.BroadcasterId && m.CreatedAt >= windowStart,
            cancellationToken
        );
    }

    public Task HandleAsync(
        ChatMessageDeletedEvent @event,
        CancellationToken cancellationToken = default
    ) =>
        MarkDeletedAsync(
            m => m.BroadcasterId == @event.BroadcasterId && m.Id == @event.MessageId,
            cancellationToken
        );

    public Task HandleAsync(
        ChatUserMessagesClearedEvent @event,
        CancellationToken cancellationToken = default
    )
    {
        DateTime windowStart = WindowStart(@event.OccurredAt);
        return MarkDeletedAsync(
            m =>
                m.BroadcasterId == @event.BroadcasterId
                && m.Provider == @event.Provider
                && m.UserId == @event.TargetUserId
                && m.CreatedAt >= windowStart,
            cancellationToken
        );
    }

    private DateTime WindowStart(DateTimeOffset occurredAt) =>
        (occurredAt == default ? time.GetUtcNow() : occurredAt).UtcDateTime - LiveChatWindow;

    private async Task MarkDeletedAsync(
        System.Linq.Expressions.Expression<Func<ChatMessage, bool>> scope,
        CancellationToken cancellationToken
    )
    {
        DateTime now = time.GetUtcNow().UtcDateTime;

        List<ChatMessage> rows = await db
            .ChatMessages.IgnoreQueryFilters()
            .Where(scope)
            .Where(m => m.Kind == "message" && m.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
            return;

        foreach (ChatMessage row in rows)
        {
            row.DeletedAt = now;
            row.UpdatedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
