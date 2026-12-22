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

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Chat.Entities;

public class ChatMessage : SoftDeletableEntity, ITenantScoped
{
    [MaxLength(255)]
    public string Id { get; set; } = null!;
    public Guid BroadcasterId { get; set; }

    // The platform this message arrived on (AuthEnums.Platform key: twitch | kick | youtube) — the same
    // vocabulary the canonical ChatMessageReceivedEvent and Channel.Provider carry. Persisted so a merged
    // multi-platform chat feed (and history scrollback) can label each line by its source; defaults to
    // twitch, the dominant provider, so pre-existing rows read correctly.
    [MaxLength(20)]
    public string Provider { get; set; } = "twitch";

    // Platform-native user id (string) of the chatter under the channel's provider (Twitch id on a Twitch
    // channel, YouTube channel id on a YouTube channel) — a first-class indexed attribute, NOT an FK to
    // Users.Id (chat is high-volume and carries the id + denormalized Username/DisplayName inline).
    [MaxLength(50)]
    public string UserId { get; set; } = null!;

    [MaxLength(255)]
    public string Username { get; set; } = null!;

    [MaxLength(255)]
    public string DisplayName { get; set; } = null!;

    [MaxLength(20)]
    public string UserType { get; set; } = null!;

    [MaxLength(7)]
    public string? ColorHex { get; set; }

    public string Message { get; set; } = null!;

    [MaxLength(20)]
    public string Kind { get; set; } = "message";

    [MaxLength(80)]
    public string? NoticeType { get; set; }

    public string? SystemText { get; set; }

    [MaxLength(20)]
    public string? AnnouncementColor { get; set; }

    [MaxLength(50)]
    public string? SourceChannelId { get; set; }

    [MaxLength(255)]
    public string? SourceChannelName { get; set; }

    [MaxLength(50)]
    public string? SubTier { get; set; }

    public int? CumulativeMonths { get; set; }
    public int? GiftCount { get; set; }
    public int? RaidViewerCount { get; set; }

    [MaxLength(50)]
    public string? RecipientUserId { get; set; }

    [MaxLength(255)]
    public string? RecipientDisplayName { get; set; }

    [MaxLength(50)]
    public string? HeldStatus { get; set; }

    public List<ChatMessageFragment> Fragments { get; set; } = [];
    public List<ChatBadge> Badges { get; set; } = [];

    /// <summary>Display-only badges the chatter wears in the shared-chat channel they typed in; null for a line typed here.</summary>
    public List<ChatBadge>? SourceBadges { get; set; }

    [MaxLength(50)]
    public string MessageType { get; set; } = "text";

    /// <summary>The Message Effect Power-up bought with this message, as Twitch names it; null when none.</summary>
    [MaxLength(50)]
    public string? AnimationId { get; set; }

    public bool IsCommand { get; set; }
    public bool IsCheer { get; set; }
    public int? BitsAmount { get; set; }
    public bool IsHighlighted { get; set; }

    [MaxLength(255)]
    public string? ReplyToMessageId { get; set; }

    [MaxLength(255)]
    public string? ReplyThreadParentMessageId { get; set; }

    public string? ReplyParentMessageBody { get; set; }

    [MaxLength(255)]
    public string? ReplyParentUserName { get; set; }

    /// <summary>The kind of a bot line (<c>BotReplyKinds</c>); null for every other line.</summary>
    [MaxLength(20)]
    public string? BotReplyKind { get; set; }

    /// <summary>The id of the chat message a bot line answers; null when it answers none.</summary>
    [MaxLength(255)]
    public string? AnswersMessageId { get; set; }

    /// <summary>The stored JSON of what a command message did (<c>StoredCommandRun</c>); null when it ran no command.</summary>
    public string? CommandOutcomeJson { get; set; }

    [MaxLength(50)]
    public string? StreamId { get; set; }

    [ForeignKey(nameof(BroadcasterId))]
    public virtual Channel Channel { get; set; } = null!;

    [ForeignKey(nameof(StreamId))]
    public virtual global::NomNomzBot.Domain.Stream.Entities.Stream? Stream { get; set; }
}
