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

/// <summary>A wave of strangers looks like a hate raid. The bot silences the marked ones, unless the channel is watch-only.</summary>
public sealed class RaidWaveSuspectedEvent : DomainEventBase
{
    /// <summary>The raid wave the bot is defending against.</summary>
    public required Guid WaveId { get; init; }

    /// <summary>What opened the wave: <c>raid</c> or <c>burst</c>.</summary>
    public required string Trigger { get; init; }
}

/// <summary>
/// The bot could not carry out part of the defence (Twitch refused the restrict call or Shield Mode).
/// Output silence still holds. Sent once per wave and kind so the moderators learn what to fix.
/// </summary>
public sealed class RaidDefenceActionFailedEvent : DomainEventBase
{
    /// <summary>The raid wave the failed call belongs to.</summary>
    public required Guid WaveId { get; init; }

    /// <summary><c>restrict</c> or <c>shield</c>.</summary>
    public required string Action { get; init; }

    /// <summary>The Twitch scope the call needs when the refusal names a missing permission.</summary>
    public string? MissingScope { get; init; }

    /// <summary>Why the call failed, as Twitch reported it.</summary>
    public required string Error { get; init; }
}
