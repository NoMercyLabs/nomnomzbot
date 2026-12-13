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

/// <summary>The values a channel starts with, and the bounds the policy accepts.</summary>
public static class AdSchedulerDefaults
{
    public const int BusyMessagesPerMinute = 20;
    public const int QuietMessagesPerMinute = 5;
    public const int HoldOffMinutes = 10;
    public const int MaxSnoozesPerStream = 3;

    public const int MaxMessagesPerMinute = 1000;
    public const int MaxHoldOffMinutes = 60;
    public const int MaxSnoozeLimit = 10;
    public const int MaxTargetAdsPerHour = 6;

    /// <summary>The bot acts only on an ad due within this many minutes: earlier, the moment may still change.</summary>
    public const int HorizonMinutes = 5;

    /// <summary>The length of a commercial the bot starts when the schedule names none.</summary>
    public const int FallbackCommercialSeconds = 60;
}
