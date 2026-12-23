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
/// A chat line the bot itself sent, as the platform delivered it back. It is its own event so that commands,
/// moderation, points, games and counts never see it. Only the chat history and the dashboard chat take it.
/// </summary>
[Event(visibility: EventVisibility.Internal)]
public sealed class BotChatLineReceivedEvent : DomainEventBase, IProviderScopedEvent
{
    /// <summary>The line, without the invisible marks the bot adds when it sends.</summary>
    public required ChatMessageReceivedEvent Line { get; init; }

    /// <inheritdoc />
    public string Provider => Line.Provider;

    /// <summary>Wraps a received line as the bot's own, on the same channel and time.</summary>
    public static BotChatLineReceivedEvent Of(ChatMessageReceivedEvent line) =>
        new()
        {
            BroadcasterId = line.BroadcasterId,
            OccurredAt = line.OccurredAt,
            IsChannelIngress = line.IsChannelIngress,
            Line = line,
        };
}
