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

namespace NomNomzBot.Api.Hubs;

/// <summary>
/// How a stored channel event reads as a chat line: its live event name, and the keys its facts stand under.
/// <c>IsPersonal</c> is false for an event nobody did (a hype train, a poll, the stream start).
/// </summary>
internal sealed record StoredChatEvent(string Type)
{
    public string[] AmountKeys { get; init; } = [];

    public string[] TitleKeys { get; init; } = [];

    public bool IsPersonal { get; init; } = true;

    /// <summary>A reward or Power-up draws as a redemption line, not as an event line.</summary>
    public bool IsRedemption { get; init; }

    /// <summary>The name shown while moderation holds the real one, or null when names are not checked.</summary>
    public string? HeldNamePlaceholder { get; init; }
}
