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

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Domain.Stream.AdScheduler;

namespace NomNomzBot.Domain.Stream.Entities;

/// <summary>
/// One channel's ad scheduler policy: the mode, the chat-rate thresholds, the hold-off after big moments, and what
/// the scheduler last did. One row per channel (unique on <see cref="BroadcasterId"/>); no row means <see cref="AdSchedulerMode.Off"/>.
/// </summary>
public class AdSchedulePolicy : ITenantScoped
{
    public Guid Id { get; set; }

    public Guid BroadcasterId { get; set; }

    public AdSchedulerMode Mode { get; set; } = AdSchedulerMode.Off;

    /// <summary>The streamer's explicit yes that the bot may start ads. <see cref="AdSchedulerMode.Full"/> needs it.</summary>
    public bool FullModeOptIn { get; set; }

    /// <summary>Chat at or above this rate (messages per minute, last 3 minutes) is busy.</summary>
    public int BusyMessagesPerMinute { get; set; } = AdSchedulerDefaults.BusyMessagesPerMinute;

    /// <summary>Chat at or below this rate is quiet.</summary>
    public int QuietMessagesPerMinute { get; set; } = AdSchedulerDefaults.QuietMessagesPerMinute;

    public int HoldOffMinutes { get; set; } = AdSchedulerDefaults.HoldOffMinutes;

    public int MaxSnoozesPerStream { get; set; } = AdSchedulerDefaults.MaxSnoozesPerStream;

    /// <summary>Ads per hour the scheduler works toward while live. 0 means no target: Twitch decides the pace.</summary>
    public int TargetAdsPerHour { get; set; }

    public bool HoldOffOnRaid { get; set; } = true;

    public bool HoldOffOnHypeTrain { get; set; } = true;

    public bool HoldOffOnSubBurst { get; set; } = true;

    public bool HoldOffOnGoal { get; set; } = true;

    /// <summary>Snoozes the bot used in the stream that began at <see cref="SnoozesStreamStart"/>.</summary>
    public int SnoozesUsed { get; set; }

    public DateTimeOffset? SnoozesStreamStart { get; set; }

    /// <summary>One of <see cref="AdDecisionCodes"/>.</summary>
    [MaxLength(40)]
    public string? LastDecision { get; set; }

    /// <summary>A raw key and value such as <c>busy_chat:40</c>; the dashboard words it.</summary>
    [MaxLength(120)]
    public string? LastDecisionReason { get; set; }

    public DateTimeOffset? LastDecisionAt { get; set; }

    /// <summary>The Twitch error code of the last refusal (<c>missing_scope</c>, <c>rate_limited</c>, ...).</summary>
    [MaxLength(40)]
    public string? LastError { get; set; }

    public DateTimeOffset? LastErrorAt { get; set; }

    /// <summary>Twitch refused for a reason a retry cannot fix; the scheduler waits until the streamer saves the policy.</summary>
    public bool ErrorBlocked { get; set; }

    [ForeignKey(nameof(BroadcasterId))]
    public virtual Channel Channel { get; set; } = null!;
}
