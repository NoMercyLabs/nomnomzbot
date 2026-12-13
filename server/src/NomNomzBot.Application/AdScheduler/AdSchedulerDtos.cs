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

using NomNomzBot.Domain.Stream.AdScheduler;

namespace NomNomzBot.Application.AdScheduler;

/// <summary>The policy the streamer edits. The whole record goes up on save.</summary>
public sealed record AdSchedulerSettingsDto(
    AdSchedulerMode Mode,
    bool FullModeOptIn,
    int BusyMessagesPerMinute,
    int QuietMessagesPerMinute,
    int HoldOffMinutes,
    int MaxSnoozesPerStream,
    int TargetAdsPerHour,
    bool HoldOffOnRaid,
    bool HoldOffOnHypeTrain,
    bool HoldOffOnSubBurst,
    bool HoldOffOnGoal
);

/// <summary>The chat signal the scheduler reads: the rate over 3 minutes, the chatters, and the recent hour's average.</summary>
public sealed record AdSchedulerSignalDto(
    double MessagesPerMinute,
    int UniqueChatters,
    double BaselineMessagesPerMinute
);

/// <summary>Whether a platform lets the bot control ads. A platform without it shows "not supported" on the page.</summary>
public sealed record AdSchedulerPlatformDto(string Platform, bool Supported);

/// <summary>The policy plus what the scheduler sees and did: the live signal, the next ad, the last decision and the last Twitch refusal.</summary>
public sealed record AdSchedulerStatusDto(
    AdSchedulerSettingsDto Settings,
    AdSchedulerSignalDto Signal,
    DateTimeOffset? NextAdAt,
    string? LastDecision,
    string? LastDecisionReason,
    DateTimeOffset? LastDecisionAt,
    string? LastError,
    DateTimeOffset? LastErrorAt,
    bool ErrorBlocked,
    IReadOnlyList<AdSchedulerPlatformDto> Platforms
);
