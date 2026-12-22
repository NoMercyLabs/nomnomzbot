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

namespace NomNomzBot.Domain.Chat.ValueObjects;

/// <summary>
/// The two kinds of bot chat message. The source that produces a message sets its kind; the text is never
/// guessed. A bot message with no kind counts as <see cref="NeedToKnow"/>.
/// </summary>
public static class BotReplyKinds
{
    /// <summary>The viewer needs it: a refusal, an error, a request or queue result, moderation, information.</summary>
    public const string NeedToKnow = "need_to_know";

    /// <summary>Flavor: a joke, a game, a thank-you. Hiding these never hides a need-to-know message.</summary>
    public const string Fun = "fun";

    /// <summary>The pattern a request field must match to name one of the two kinds.</summary>
    public const string Pattern = "^(need_to_know|fun)$";
}
