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

namespace NomNomzBot.Domain.Chat.Events;

/// <summary>
/// A chat line typed by a relay account the streamer named: a bot that copies chat from another platform.
/// It is its own event so that commands, currency, metrics and first-message checks never see it. Only
/// the chat history and the dashboard chat take it, marked as relayed.
/// </summary>
[Event(visibility: EventVisibility.Internal)]
public sealed class RelayedChatMessageReceivedEvent : DomainEventBase, IProviderScopedEvent
{
    /// <summary>The message type a relayed line carries in the chat history and the dashboard chat.</summary>
    public const string RelayedMessageType = "relayed";

    /// <summary>The line as the platform delivered it.</summary>
    public required ChatMessageReceivedEvent Line { get; init; }

    /// <inheritdoc />
    public string Provider => Line.Provider;

    /// <summary>Wraps a received line as a relayed one, on the same channel and time.</summary>
    public static RelayedChatMessageReceivedEvent Of(ChatMessageReceivedEvent line) =>
        new()
        {
            BroadcasterId = line.BroadcasterId,
            OccurredAt = line.OccurredAt,
            IsChannelIngress = line.IsChannelIngress,
            Line = line,
        };
}
