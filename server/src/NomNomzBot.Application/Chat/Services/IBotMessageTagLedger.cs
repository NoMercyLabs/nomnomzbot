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

using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Application.Chat.Services;

/// <summary>
/// What the sender knows about a bot chat message that the platform does not echo back: its kind and the
/// message it answers.
/// </summary>
/// <param name="Kind">The kind of the message (<c>BotReplyKinds</c>).</param>
/// <param name="AnswersMessageId">The id of the chat message it answers; null when it answers none.</param>
public sealed record BotMessageTag(string Kind, string? AnswersMessageId)
{
    /// <summary>
    /// The tag of a bot line. One the sender did not tag (a raid call-out, a timer) counts as need-to-know, so
    /// every bot line has a kind and is known as the bot's.
    /// </summary>
    public static BotMessageTag OrNeedToKnow(BotMessageTag? tag) =>
        tag ?? new(BotReplyKinds.NeedToKnow, AnswersMessageId: null);
}

/// <summary>
/// A short memory between the one bot sender and the chat history: the sender tags the text it is about to
/// send, and the history and the live feed read the tag when the platform echoes that text back as the bot's
/// own chat line. The kind is set where the message is made; it is never guessed from the text.
/// </summary>
public interface IBotMessageTagLedger
{
    /// <summary>Remembers the tag of <paramref name="text"/>, the text about to be sent in the channel.</summary>
    void Tag(Guid broadcasterId, string text, BotMessageTag tag);

    /// <summary>
    /// The tag of the newest tagged text that <paramref name="echoText"/> carries; null when none. Ask it only
    /// for a line the bot sent: a viewer who types the same words must get no tag.
    /// </summary>
    BotMessageTag? Find(Guid broadcasterId, string echoText);
}
