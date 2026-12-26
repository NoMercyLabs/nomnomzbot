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

namespace NomNomzBot.Application.Moderation.Dtos;

public sealed record ModerationRuleListItem(
    int Id,
    string Name,
    string Type,
    bool IsEnabled,
    string Action,
    int? DurationSeconds,
    DateTime CreatedAt
);

public sealed record ModerationRuleDetail(
    int Id,
    string Name,
    string Type,
    bool IsEnabled,
    string Action,
    int? DurationSeconds,
    string? Reason,
    Dictionary<string, object?> Settings,
    List<string> ExemptRoles,
    DateTime CreatedAt,
    DateTime UpdatedAt
);

public sealed record ModerationActionLog(
    string Id,
    string Action,
    string ModeratorId,
    string ModeratorUsername,
    string? TargetUserId,
    string? TargetUsername,
    string? Reason,
    int? DurationSeconds,
    DateTime Timestamp,
    // The platform of TargetUserId; null on an old action whose platform is not known.
    string? Platform = null
);

/// <summary>
/// A per-user moderation summary for the mod panel — the bot's RECORDED actions against one viewer in a channel
/// (bans / timeouts / warns / unbans, counts + the most recent). This is the bot's own action history, not Twitch's
/// complete record: actions taken outside the bot (Twitch's UI, other tools) are not counted here.
/// </summary>
public sealed record UserModerationContextDto(
    string UserId,
    string? Username,
    int BanCount,
    int TimeoutCount,
    int WarnCount,
    int UnbanCount,
    string? LastActionType,
    DateTime? LastActionAt,
    IReadOnlyList<ModerationActionLog> RecentActions,
    // The viewer's bot-side standings (J.12) — one entry per platform identity, empty when normal.
    IReadOnlyList<ModerationStandingDto> Standings,
    // The J.4/J.5 projections (moderation.md §3.8) — null until the viewer has projected history.
    // Unlike the counts above (the bot's own recorded actions), the projection counts EVERY
    // Twitch-side action the EventSub facts carried.
    UserModerationHistorySummaryDto? History = null,
    UserTrustSummaryDto? Trust = null,
    // Twitch's suspicious-user flag in this channel: "none" | "active_monitoring" | "restricted".
    string LowTrustStatus = "none"
);

/// <summary>The J.4 rollup as the mod panel shows it.</summary>
public sealed record UserModerationHistorySummaryDto(
    int TimeoutCount,
    int BanCount,
    int WarningCount,
    int MessagesDeletedCount,
    DateTime? FirstSeenAt,
    DateTime? LastActionAt,
    string? LastActionType,
    DateTime? LastWarningAt = null,
    DateTime? LastWarningAcknowledgedAt = null
);

/// <summary>The J.5 trust + heat pair as the mod panel shows it.</summary>
public sealed record UserTrustSummaryDto(
    decimal TrustScore,
    decimal HeatScore,
    DateTime ComputedAt
);

/// <summary>One platform identity's bot-side standing (J.12): muted | shadowbanned | blacklisted.</summary>
public sealed record ModerationStandingDto(
    string UserId,
    string Provider,
    string Standing,
    string? Reason,
    DateTime UpdatedAt
);

/// <summary>Request body for setting a viewer's bot-side standing.</summary>
public sealed record SetModerationStandingRequest(string Provider, string Standing, string? Reason);

public sealed record CreateModerationRuleRequest
{
    public required string Name { get; init; }
    public required string Type { get; init; }
    public required string Action { get; init; }
    public int? DurationSeconds { get; init; }
    public string? Reason { get; init; }
    public Dictionary<string, object?>? Settings { get; init; }
    public List<string>? ExemptRoles { get; init; }
}

public sealed record UpdateModerationRuleRequest
{
    public string? Name { get; init; }
    public string? Action { get; init; }
    public int? DurationSeconds { get; init; }
    public string? Reason { get; init; }
    public Dictionary<string, object?>? Settings { get; init; }
    public List<string>? ExemptRoles { get; init; }
    public bool? IsEnabled { get; init; }
}

public sealed record PerformModerationActionRequest
{
    public required string Action { get; init; }
    public required string TargetUserId { get; init; }
    public string? Reason { get; init; }
    public int? DurationSeconds { get; init; }
}

public sealed record ModerationActionResult(bool Success, string? Message);

// ─── User notes (mod panel) ────────────────────────────────────────────────────

/// <summary>One moderator note pinned to a viewer — free-text context the mod team shares about them.</summary>
public sealed record UserNoteDto(
    int Id,
    string SubjectUserId,
    string Content,
    bool Pinned,
    string? AuthorName,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    // The platform of SubjectUserId; null on an old note whose platform is not known.
    string? Platform = null
);

/// <summary>Add a note about a viewer.</summary>
public sealed record CreateUserNoteRequest
{
    public required string Content { get; init; }
    public bool Pinned { get; init; }
}

/// <summary>Edit a note's text and/or pinned state (only the supplied fields change).</summary>
public sealed record UpdateUserNoteRequest
{
    public string? Content { get; init; }
    public bool? Pinned { get; init; }
}

// ─── AutoMod Config ──────────────────────────────────────────────────────────

public sealed record AutomodLinkFilterDto(bool Enabled, List<string> Whitelist);

public sealed record AutomodCapsFilterDto(bool Enabled, int Threshold);

public sealed record AutomodBannedPhrasesDto(bool Enabled, List<string> Phrases);

public sealed record AutomodEmoteSpamDto(bool Enabled, int MaxEmotes);

public sealed record AutomodConfigDto(
    AutomodLinkFilterDto LinkFilter,
    AutomodCapsFilterDto CapsFilter,
    AutomodBannedPhrasesDto BannedPhrases,
    AutomodEmoteSpamDto EmoteSpam,
    // The J.5 heat threshold (moderation.md §3.8): UserHeatThresholdCrossedEvent fires when a viewer's
    // HeatScore crosses this upward. Stored configs predating the field deserialize to 0 → readers treat
    // <= 0 as the default (80).
    int HeatTimeoutThreshold = 80,
    // Whether crossing that threshold actually times the viewer out (J.7 AutoTimeoutOnHeat).
    // DEFAULT OFF, and deliberately so: this is the one setting that lets the bot punish a viewer with
    // no human in the loop, so a channel opts in rather than discovering it. Off, a crossing only
    // flags for review. The broadcaster, moderators and VIPs are NEVER auto-timed-out at any setting.
    bool AutoTimeoutOnHeat = false,
    // Timeout length applied when AutoTimeoutOnHeat fires. Stored configs predating the field
    // deserialize to 0 → readers treat <= 0 as the default (600s / 10 minutes).
    int HeatTimeoutSeconds = 600
);

// ─── Bans ────────────────────────────────────────────────────────────────────

/// <summary><c>Platform</c> is <c>twitch</c> or <c>youtube</c>: the platform that holds the ban.</summary>
public sealed record BannedUserDto(
    string UserId,
    string Username,
    string? Reason,
    string BannedBy,
    DateTime BannedAt,
    string Platform
);

// ─── Moderator roster ──────────────────────────────────────────────────────────

/// <summary>One Twitch moderator currently granted on the channel.</summary>
public sealed record ModeratorDto(string UserId, string Username);

/// <summary>Grant or revoke a viewer's moderator privileges, identified by their Twitch user id.</summary>
public sealed record ModeratorRequest
{
    public required string TargetTwitchUserId { get; init; }
}

// ─── Unban requests ────────────────────────────────────────────────────────────

/// <summary>One unban request in the channel's queue, read live from Twitch — the requesting viewer, their
/// appeal text, its status, and (once resolved) the moderator and resolution note.</summary>
public sealed record UnbanRequestDto(
    string Id,
    string UserId,
    string UserLogin,
    string UserName,
    string Text,
    string Status,
    DateTime CreatedAt,
    DateTime? ResolvedAt,
    string? ResolvedBy,
    string? ResolutionText
);

/// <summary>
/// Approve or deny a pending unban request, with an optional note the viewer sees. Approving reverses a
/// ban instantly and irreversibly (from the dashboard's perspective — Twitch offers no "re-ban on regret"), so
/// <see cref="Confirm"/> must be explicitly set true on approval; a bare <c>Approve: true</c> with no confirmation
/// is rejected rather than acted on. Denial carries no such risk and needs no confirmation.
/// </summary>
public sealed record ResolveUnbanRequestRequest
{
    public required bool Approve { get; init; }
    public string? Note { get; init; }
    public bool Confirm { get; init; }
}

// ─── Per-user enforcement (warn / suspicious) ──────────────────────────────────

/// <summary>Issue a warning to a chatter — they must acknowledge it before chatting again (Twitch Warn Chat User).</summary>
public sealed record WarnUserRequest
{
    public required string TargetUserId { get; init; }
    public required string Reason { get; init; }
}

/// <summary>Flag a chatter as suspicious — <c>active_monitoring</c> (watch) or <c>restricted</c> (their messages are held).</summary>
public sealed record SetSuspiciousStatusRequest
{
    public required string TargetUserId { get; init; }
    public required string Status { get; init; }
}

/// <summary>The suspicious-user flag a chatter has now: <c>none</c>, <c>active_monitoring</c> or <c>restricted</c>.</summary>
public sealed record SuspiciousFlagDto(string UserId, string Status);

/// <summary>A chatter's suspicious-user status after an add/clear, read back from Twitch — the resulting status and any monitoring types.</summary>
public sealed record SuspiciousStatusDto(
    string UserId,
    string Status,
    IReadOnlyList<string> Types,
    DateTime UpdatedAt
);

// ─── Mod Log ─────────────────────────────────────────────────────────────────

public sealed record ModLogEntryDto(
    string Id,
    string Action,
    string Moderator,
    string? Target,
    string? Reason,
    DateTime Timestamp,
    int? Duration
);
