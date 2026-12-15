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

namespace NomNomzBot.Domain.Moderation.Events;

using Platform;

/// <summary>When a moderation action is taken against a viewer in the channel.</summary>
public sealed class ModerationActionTakenEvent : DomainEventBase
{
    /// <summary>The Twitch id of the channel where the action happened (a number as text).</summary>
    public required string ChannelId { get; init; }

    /// <summary>The Twitch user id of the moderator who took the action (a number as text).</summary>
    public required string ModeratorId { get; init; }

    /// <summary>The Twitch user id of the viewer the action was taken against (a number as text).</summary>
    public required string TargetUserId { get; init; }

    /// <summary>The kind of action, as Twitch names it, for example ban or timeout.</summary>
    public required string ActionType { get; init; }

    /// <summary>The reason given for the action. Empty when no reason was given.</summary>
    public required string? Reason { get; init; }

    /// <summary>The display name of the moderator. Empty when the source did not name them.</summary>
    public string ModeratorDisplayName { get; init; } = string.Empty;

    /// <summary>The id of the chat message a <c>delete</c> action removed; null for every other action.</summary>
    public string? MessageId { get; init; }

    /// <summary>The length an action carries, in seconds: a timeout's remaining time, the slow-mode wait or the follower-only age. Null for other actions.</summary>
    public int? DetailSeconds { get; init; }

    /// <summary>The text an action carries: the blocked or permitted terms, or the moderator's note on an unban request. Null for other actions.</summary>
    public string? DetailText { get; init; }
}
