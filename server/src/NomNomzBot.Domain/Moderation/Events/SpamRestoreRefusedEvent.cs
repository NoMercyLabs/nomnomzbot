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
/// The spam defense found that a group it punished was not spam, and the platform refused to lift the
/// punishment of some accounts. Those people are still banned or timed out, so the channel is told.
/// </summary>
public sealed class SpamRestoreRefusedEvent : DomainEventBase
{
    /// <summary>The platform user ids that are still punished.</summary>
    public required IReadOnlyList<string> AccountIds { get; init; }

    /// <summary>The first refusal the platform gave; empty when it gave none.</summary>
    public required string Reason { get; init; }
}
