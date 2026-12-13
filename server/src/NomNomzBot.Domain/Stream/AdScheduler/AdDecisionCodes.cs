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

namespace NomNomzBot.Domain.Stream.AdScheduler;

/// <summary>What the scheduler last did. The reason beside each code is a raw key and value; the dashboard words it.</summary>
public static class AdDecisionCodes
{
    public const string Snoozed = "snoozed";
    public const string Started = "started";

    /// <summary>The bot started an ad early to keep the channel on its ads-per-hour target.</summary>
    public const string TargetStarted = "target_started";

    /// <summary>Chat is busy, but the stream used its snooze limit.</summary>
    public const string BusyLimitReached = "busy_limit_reached";

    /// <summary>Chat is busy, but Twitch has no snooze left for the channel.</summary>
    public const string NoSnoozeLeft = "no_snooze_left";

    /// <summary>A big moment holds the ad back, and the bot cannot snooze it.</summary>
    public const string HeldOff = "held_off";
}
