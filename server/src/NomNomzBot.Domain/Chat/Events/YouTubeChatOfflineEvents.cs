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
/// The bot tried to send a chat message to YouTube while the streamer was not live there. YouTube has no
/// live chat while offline, so the message was not sent. Published once per offline period, on the
/// streamer's PRIMARY channel (where the YouTube connection and the inbox live).
/// </summary>
public sealed class YouTubeChatSendOfflineEvent : DomainEventBase
{
    /// <summary>The provisioned YouTube tenant channel the message was meant for.</summary>
    public required Guid YouTubeChannelId { get; init; }
}

/// <summary>
/// The streamer went live on YouTube after a <see cref="YouTubeChatSendOfflineEvent"/>, so the bot can talk
/// there again. Published once, on the primary channel, so the inbox item clears by itself.
/// </summary>
public sealed class YouTubeChatSendResumedEvent : DomainEventBase;
