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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Chat.Entities;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation;

namespace NomNomzBot.Infrastructure.Chat.EventHandlers;

/// <summary>
/// Persists every incoming chat message to the <c>ChatMessages</c> table (upsert by <c>MessageId</c>) so that
/// community stats, user message counts, and the chat feed history are all backed by real data from the live stream.
/// Idempotent: a duplicate EventSub delivery for the same message id overwrites (no duplicate rows). This runs on the
/// hot path alongside <see cref="ChatColorRecorder"/> and <see cref="ChatMessageHandler"/> — it is intentionally
/// lightweight: one read (duplicate check) + one insert, scoped to the caller's request lifetime.
/// </summary>
public sealed class ChatMessagePersistenceHandler(
    IApplicationDbContext db,
    IHeldTextService? heldText = null,
    IBotMessageTagLedger? tags = null,
    HeldChatLineLedger? heldLines = null
)
    : IEventHandler<ChatMessageReceivedEvent>,
        IEventHandler<RelayedChatMessageReceivedEvent>,
        IEventHandler<HeldChatLineReplayedEvent>,
        IOrderedEventHandler,
        IOnboardingExemptHandler
{
    /// <summary>
    /// After the chat filter (-100) and before the command handler (0): a command's outcome is stored on the
    /// row of the message that asked for it, so that row has to exist when the command has run.
    /// </summary>
    public int Order => -50;

    // An approved held line skipped the history while it was held; its hold is lifted, so it is kept now.
    public Task HandleAsync(
        HeldChatLineReplayedEvent @event,
        CancellationToken cancellationToken = default
    ) => SaveAsync(@event.Line, @event.Line.MessageType, cancellationToken);

    public Task HandleAsync(
        ChatMessageReceivedEvent @event,
        CancellationToken cancellationToken = default
    ) => PersistAsync(@event, @event.MessageType, cancellationToken);

    // A relayed line is kept in the history, typed as relayed, so the chat can show it apart.
    public Task HandleAsync(
        RelayedChatMessageReceivedEvent @event,
        CancellationToken cancellationToken = default
    ) =>
        PersistAsync(
            @event.Line,
            RelayedChatMessageReceivedEvent.RelayedMessageType,
            cancellationToken
        );

    private async Task PersistAsync(
        ChatMessageReceivedEvent @event,
        string messageType,
        CancellationToken cancellationToken
    )
    {
        if (@event.BroadcasterId == Guid.Empty || string.IsNullOrEmpty(@event.MessageId))
            return;

        if (
            heldText is not null
            && @event.Provider == AuthEnums.Platform.Twitch
            && !string.IsNullOrWhiteSpace(@event.Message)
            && await heldText.IsChatLineHeldAsync(
                @event.BroadcasterId,
                @event.UserId,
                @event.Message,
                @event.OccurredAt,
                cancellationToken
            )
        )
        {
            // Persistence now reads the hold before the command handler does; an approval that lands between
            // the two reads must still hand this line back, or it would run but never reach the history.
            heldLines?.RememberDropped(@event);
            return;
        }

        await SaveAsync(@event, messageType, cancellationToken);
    }

    private async Task SaveAsync(
        ChatMessageReceivedEvent @event,
        string messageType,
        CancellationToken cancellationToken
    )
    {
        bool exists = await db.ChatMessages.AnyAsync(
            m => m.Id == @event.MessageId,
            cancellationToken
        );

        if (exists)
            return;

        BotMessageTag? tag = tags?.Find(@event.BroadcasterId, @event.Message);
        ChatMessage msg = new()
        {
            BotReplyKind = tag?.Kind,
            AnswersMessageId = tag?.AnswersMessageId,
            Id = @event.MessageId,
            BroadcasterId = @event.BroadcasterId,
            Provider = @event.Provider,
            UserId = @event.UserId,
            Username = @event.UserLogin,
            DisplayName = @event.UserDisplayName,
            UserType = ResolveUserType(@event),
            ColorHex = @event.ColorHex,
            Message = @event.Message,
            SourceChannelId = @event.SourceChannelId,
            SourceChannelName = @event.SourceChannelName,
            Fragments = [.. @event.Fragments],
            Badges = [.. @event.Badges],
            SourceBadges = @event.SourceBadges is null ? null : [.. @event.SourceBadges],
            MessageType = messageType,
            AnimationId = @event.AnimationId,
            IsCommand = !string.IsNullOrEmpty(@event.Message) && @event.Message.StartsWith('!'),
            IsCheer = @event.Bits > 0,
            BitsAmount = @event.Bits > 0 ? @event.Bits : null,
            IsHighlighted = string.Equals(
                @event.MessageType,
                "channel_points_highlighted",
                StringComparison.OrdinalIgnoreCase
            ),
            ReplyToMessageId = @event.ReplyParentMessageId,
            ReplyThreadParentMessageId = @event.ReplyThreadParentMessageId,
            ReplyParentMessageBody = @event.ReplyParentMessageBody,
            ReplyParentUserName = @event.ReplyParentUserName,
            CreatedAt = @event.OccurredAt.UtcDateTime,
        };

        db.ChatMessages.Add(msg);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static string ResolveUserType(ChatMessageReceivedEvent @event)
    {
        if (@event.IsBroadcaster)
            return "broadcaster";
        if (@event.IsModerator)
            return "moderator";
        if (@event.IsVip)
            return "vip";
        if (@event.IsSubscriber)
            return "subscriber";
        return "viewer";
    }
}
