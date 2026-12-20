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

namespace NomNomzBot.Domain.Moderation.Events;

/// <summary>
/// A held chat line was approved, by a moderator on Twitch or through the dashboard. The bot dropped that
/// line while it was held, so it handles the line once now. A denied or expired line raises no such event.
/// </summary>
public sealed class HeldChatLineApprovedEvent : DomainEventBase
{
    /// <summary>The id of the held chat message, the same id the line carried when it was dropped.</summary>
    public required string MessageId { get; init; }
}
