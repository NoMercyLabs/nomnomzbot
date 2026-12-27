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

using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Moderation.Events;

/// <summary>
/// A review-queue item was opened or changed state. The moderators' chat feed shows it as a line that needs
/// attention and updates that line in place when anyone resolves it.
/// </summary>
public sealed class ModerationQueueItemChangedEvent : DomainEventBase
{
    /// <summary>The queue item's id.</summary>
    public required Guid ItemId { get; init; }

    /// <summary>What held or flagged it, as the lower-case source name (automod, chatfilter, suspicioususer, …).</summary>
    public required string Source { get; init; }

    /// <summary>The lower-case queue status: pending, approved, denied, actioned or expired.</summary>
    public required string Status { get; init; }

    /// <summary>The Twitch user id of the chatter the item is about. Empty when unknown.</summary>
    public string? TargetTwitchUserId { get; init; }

    /// <summary>The chatter's name as shown when the item was opened.</summary>
    public string? TargetUsername { get; init; }

    /// <summary>The held text, or the reason of a flag.</summary>
    public string? Message { get; init; }

    /// <summary>Why it was held: the AutoMod category, or the name of the bot's own rule.</summary>
    public string? Category { get; init; }

    /// <summary>For a chat filter: true when the line was deleted, false when it is still in chat. Empty when unknown.</summary>
    public bool? RemovedFromChat { get; init; }

    /// <summary>When the item was opened, in UTC.</summary>
    public required DateTime HeldAt { get; init; }

    /// <summary>When it was resolved, in UTC. Empty while it is open.</summary>
    public DateTime? ResolvedAt { get; init; }

    /// <summary>The display name of who resolved it. Empty while open, or when Twitch expired it.</summary>
    public string? ResolvedByName { get; init; }

    /// <summary>The recorded verdict (approved, denied, denied_banned, expired, …). Empty while open.</summary>
    public string? ResolutionAction { get; init; }
}
