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

using System.Text.Json.Serialization;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// The <c>data[]</c> element of Helix <c>POST /chat/messages</c>: Twitch's id of the message, whether it was
/// sent, and why it was dropped when it was not. The transport reads Web defaults, so snake_case names are explicit.
/// </summary>
public sealed class HelixSentChatMessage
{
    [JsonPropertyName("message_id")]
    public string? MessageId { get; init; }

    [JsonPropertyName("is_sent")]
    public bool IsSent { get; init; }

    [JsonPropertyName("drop_reason")]
    public DropReasonWire? DropReason { get; init; }

    /// <summary>Why Twitch dropped the message: a code such as <c>automod_held</c> and a plain message.</summary>
    public sealed class DropReasonWire
    {
        public string Code { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
    }
}
