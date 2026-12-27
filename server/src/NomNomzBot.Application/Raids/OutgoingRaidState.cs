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

namespace NomNomzBot.Application.Raids;

/// <summary>Where a raid out of the channel stands.</summary>
public enum OutgoingRaidStatus
{
    /// <summary>The countdown runs; the raid can still be cancelled.</summary>
    Started,

    /// <summary>The raid was cancelled before it left.</summary>
    Cancelled,

    /// <summary>The viewers moved to the other channel.</summary>
    Gone,
}

/// <summary>
/// The channel a raid goes to. <paramref name="Viewers"/> is how many viewers go along: only Twitch counts them,
/// so it is null in the bot's own report of a raid.
/// </summary>
public sealed record OutgoingRaidTarget(string UserId, string DisplayName, int? Viewers = null);

/// <summary>
/// The raid that is going out of a channel. <paramref name="LeavesAt"/> is the end of the countdown Twitch shows;
/// the raid can leave a little later. After <paramref name="ShowUntil"/> there is nothing to show any more.
/// </summary>
public sealed record OutgoingRaidState(
    OutgoingRaidStatus Status,
    OutgoingRaidTarget Target,
    DateTimeOffset StartedAt,
    DateTimeOffset LeavesAt,
    DateTimeOffset ShowUntil
);
