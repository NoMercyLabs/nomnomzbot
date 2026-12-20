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

using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Domain.Moderation.Events;

/// <summary>
/// A held chat line the bot dropped was approved, so it runs now, once. It is its own event so that only the
/// command path and the chat history take it: moderation, spam and activity handlers saw the line already.
/// </summary>
[Event(visibility: EventVisibility.Internal)]
public sealed class HeldChatLineReplayedEvent : DomainEventBase
{
    /// <summary>The line as the platform delivered it.</summary>
    public required ChatMessageReceivedEvent Line { get; init; }

    /// <summary>Wraps a dropped line for its one run, on the same channel and time.</summary>
    public static HeldChatLineReplayedEvent Of(ChatMessageReceivedEvent line) =>
        new()
        {
            BroadcasterId = line.BroadcasterId,
            OccurredAt = line.OccurredAt,
            IsChannelIngress = line.IsChannelIngress,
            Line = line,
        };
}
