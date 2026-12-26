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

using System.Text.Json;
using NomNomzBot.Api.Hubs.Dtos;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Chat;

namespace NomNomzBot.Api.Hubs.Broadcasters;

/// <summary>Broadcasts chat cleared events to dashboard AND overlay/widget clients (mirrors ChatMessageBroadcastHandler's fan-out — a chat_box overlay must drop every rendered message the SAME instant the dashboard does).</summary>
public sealed class ChatClearedBroadcastHandler : IEventHandler<ChatClearedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IWidgetNotifier _widgets;
    private readonly IApplicationDbContext _db;

    public ChatClearedBroadcastHandler(
        IDashboardNotifier notifier,
        IWidgetNotifier widgets,
        IApplicationDbContext db
    )
    {
        _notifier = notifier;
        _widgets = widgets;
        _db = db;
    }

    public async Task HandleAsync(ChatClearedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        bool keepsMessages = await StreamEndChatClear.IsCleanupAsync(
            _db,
            @event.BroadcasterId,
            @event.OccurredAt,
            ct
        );
        ChatClearedDto dto = new(@event.ClearedByUserId, keepsMessages);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "chat_cleared",
            dto,
            ct
        );

        await _widgets.BroadcastOverlayEventAsync(
            @event.BroadcasterId.ToString(),
            new("ChatCleared", JsonSerializer.Serialize(dto, OverlayWireJson.Options)),
            ct
        );
        await WidgetAlertDispatch.RouteAsync(
            _db,
            _widgets,
            @event.BroadcasterId,
            "ChatCleared",
            dto,
            excludeWidgetId: null,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>Broadcasts message deleted events to dashboard AND overlay/widget clients.</summary>
public sealed class ChatMessageDeletedBroadcastHandler : IEventHandler<ChatMessageDeletedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IWidgetNotifier _widgets;
    private readonly IApplicationDbContext _db;

    public ChatMessageDeletedBroadcastHandler(
        IDashboardNotifier notifier,
        IWidgetNotifier widgets,
        IApplicationDbContext db
    )
    {
        _notifier = notifier;
        _widgets = widgets;
        _db = db;
    }

    public async Task HandleAsync(ChatMessageDeletedEvent @event, CancellationToken ct = default)
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        MessageDeletedDto dto = new(@event.MessageId, @event.DeletedByUserId, @event.TargetUserId);

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "message_deleted",
            dto,
            ct
        );

        await _widgets.BroadcastOverlayEventAsync(
            @event.BroadcasterId.ToString(),
            new("MessageDeleted", JsonSerializer.Serialize(dto, OverlayWireJson.Options)),
            ct
        );
        await WidgetAlertDispatch.RouteAsync(
            _db,
            _widgets,
            @event.BroadcasterId,
            "MessageDeleted",
            dto,
            excludeWidgetId: null,
            @event.EventId.ToString(),
            ct
        );
    }
}

/// <summary>
/// Names the moderator on a deleted line. Twitch's <c>channel.chat.message_delete</c> never says who deleted the
/// message; the <c>channel.moderate</c> <c>delete</c> action does. This pushes a second, named <c>message_deleted</c>
/// to the DASHBOARD ONLY: the unnamed <see cref="ChatMessageDeletedEvent"/> already stored the deletion, retracted the
/// overlays and journaled it once, so no second <see cref="ChatMessageDeletedEvent"/> is published. The dashboard
/// upgrades the line's tag from "deleted" to "deleted by Ana".
/// </summary>
public sealed class ModerationDeleteBroadcastHandler : IEventHandler<ModerationActionTakenEvent>
{
    private readonly IDashboardNotifier _notifier;

    public ModerationDeleteBroadcastHandler(IDashboardNotifier notifier)
    {
        _notifier = notifier;
    }

    public async Task HandleAsync(ModerationActionTakenEvent @event, CancellationToken ct = default)
    {
        if (
            @event.BroadcasterId == Guid.Empty
            || @event.ActionType != "delete"
            || string.IsNullOrEmpty(@event.MessageId)
        )
            return;

        MessageDeletedDto dto = new(
            @event.MessageId,
            @event.ModeratorId,
            @event.TargetUserId,
            @event.ModeratorDisplayName
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "message_deleted",
            dto,
            ct
        );
    }
}

/// <summary>
/// Broadcasts a targeted per-user message purge (EventSub <c>channel.chat.clear_user_messages</c> — a moderator
/// clearing everything from ONE chatter, distinct from a whole-channel <see cref="ChatClearedEvent"/>) to
/// dashboard AND overlay/widget clients. Previously had NO handler at all — the event was published but never
/// reached anything, so a per-user purge silently did nothing outside Twitch's own chat.
/// </summary>
public sealed class ChatUserMessagesClearedBroadcastHandler
    : IEventHandler<ChatUserMessagesClearedEvent>
{
    private readonly IDashboardNotifier _notifier;
    private readonly IWidgetNotifier _widgets;
    private readonly IApplicationDbContext _db;

    public ChatUserMessagesClearedBroadcastHandler(
        IDashboardNotifier notifier,
        IWidgetNotifier widgets,
        IApplicationDbContext db
    )
    {
        _notifier = notifier;
        _widgets = widgets;
        _db = db;
    }

    public async Task HandleAsync(
        ChatUserMessagesClearedEvent @event,
        CancellationToken ct = default
    )
    {
        if (@event.BroadcasterId == Guid.Empty)
            return;

        UserMessagesClearedDto dto = new(
            @event.TargetUserId,
            @event.TargetUserDisplayName,
            @event.TargetUserLogin,
            @event.Provider
        );

        await _notifier.NotifyChannelAsync(
            @event.BroadcasterId.ToString(),
            "user_messages_cleared",
            dto,
            ct
        );

        await _widgets.BroadcastOverlayEventAsync(
            @event.BroadcasterId.ToString(),
            new("UserMessagesCleared", JsonSerializer.Serialize(dto, OverlayWireJson.Options)),
            ct
        );
        await WidgetAlertDispatch.RouteAsync(
            _db,
            _widgets,
            @event.BroadcasterId,
            "UserMessagesCleared",
            dto,
            excludeWidgetId: null,
            @event.EventId.ToString(),
            ct
        );
    }
}
