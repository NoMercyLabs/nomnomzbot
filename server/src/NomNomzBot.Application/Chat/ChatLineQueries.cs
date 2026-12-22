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

using NomNomzBot.Domain.Chat.Entities;

namespace NomNomzBot.Application.Chat;

/// <summary>The one filter for every query that counts, ranks or lists people by their chat.</summary>
public static class ChatLineQueries
{
    /// <summary>
    /// The lines a person wrote. The table also holds notices, moderation rows, held lines and the bot's own
    /// lines; those name no writer, or name a person who wrote nothing.
    /// </summary>
    public static IQueryable<ChatMessage> WrittenByPeople(this IQueryable<ChatMessage> lines) =>
        lines.Where(line => line.Kind == "message" && line.BotReplyKind == null);
}
