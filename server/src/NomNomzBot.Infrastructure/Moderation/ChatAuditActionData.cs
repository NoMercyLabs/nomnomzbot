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

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The recorded shape of a <c>chat_action</c> row: one chat message a moderator removed on the dashboard.
/// The writer and the strike reader share it, so a row is found by the exact text that was stored.
/// </summary>
internal sealed class ChatAuditActionData
{
    public const string RecordType = "chat_action";

    public string Action { get; set; } = string.Empty;
    public string MessageId { get; set; } = string.Empty;

    public static string Deletion(string messageId) =>
        JsonSerializer.Serialize(
            new ChatAuditActionData { Action = "message_deleted", MessageId = messageId }
        );
}
