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

namespace NomNomzBot.Api.Hubs.Dtos;

/// <summary>Generic channel event wrapper sent via SignalR ChannelEvent method.</summary>
public record ChannelEventDto(
    string Type,
    string BroadcasterId,
    string? UserId,
    string? UserDisplayName,
    object? Data,
    string Timestamp,
    // The id and the platform the chat history gives this event, so a client that reads both shows it once.
    // Null for an event the chat does not draw.
    string? EventId = null,
    string? Provider = null
);

/// <summary>Generic alert DTO for one-off dashboard notifications.</summary>
public record AlertDto(string Type, string? Message, object? Data);

// ─── Alert-specific data DTOs (used as ChannelEventDto.Data) ─────────────────
//
// Every alert record below also exposes the CANONICAL widget-facing vocabulary as computed, get-only
// properties on top of its own event-specific fields: `User` (the display name of whoever the alert is
// about) on all of them, plus the event's headline scalar under the name the template vocabulary already
// uses — {user}, {viewers}, {amount}, {months}. The event-specific names each record was born with
// (DisplayName / GifterDisplayName / FromDisplayName / ViewerCount / Bits / Count) are unchanged, so
// existing readers keep working; the canonical names exist because the payload is a PUBLIC contract that
// third-party widget authors code against, and "which of the four subject-name spellings does THIS event
// use?" is not something they can be expected to guess. A widget that reads `data.user` — the same word
// the seeded chat templates use — now gets a real name instead of silently falling back to a placeholder.

/// <summary>
/// <paramref name="AvatarUrl"/>/<paramref name="Pronouns"/>/<paramref name="CommunityStanding"/> are additive
/// hub-broadcast-layer enrichment (<c>IHubUserEnricher</c>) — null when the viewer has no internal <c>User</c>
/// row yet, no avatar/pronouns on file, or no recorded standing in this channel.
/// <paramref name="Provider"/>, here and on the alerts below, is the platform the viewer id belongs to: two
/// people can have the same id on two platforms. Null means Twitch.
/// </summary>
public record FollowAlertDto(
    string UserId,
    string DisplayName,
    string Login,
    DateTimeOffset? FollowedAt,
    string? AvatarUrl = null,
    string? Pronouns = null,
    string? CommunityStanding = null,
    string? Provider = null
)
{
    /// <summary>The name of the viewer, as shown in chat.</summary>
    public string User => DisplayName;
}

public record SubscriptionAlertDto(
    string UserId,
    string DisplayName,
    string Tier,
    string? Provider = null
)
{
    /// <summary>The name of the viewer, as shown in chat.</summary>
    public string User => DisplayName;
}

public record ResubAlertDto(
    string UserId,
    string DisplayName,
    string Tier,
    int Months,
    int Streak,
    string? Message,
    string? Provider = null
)
{
    /// <summary>The name of the viewer, as shown in chat.</summary>
    public string User => DisplayName;
}

public record GiftSubAlertDto(
    string? GifterId,
    string GifterDisplayName,
    string Tier,
    int Count,
    bool Anonymous,
    string? Provider = null
)
{
    /// <summary>The name of the viewer who gave the Twitch subs.</summary>
    public string User => GifterDisplayName;

    /// <summary>How many Twitch subs were given.</summary>
    public int Amount => Count;
}

public record CheerAlertDto(
    string? UserId,
    string DisplayName,
    int Bits,
    string Message,
    bool Anonymous,
    string? ImageUrl = null,
    string? Provider = null
)
{
    /// <summary>The name of the viewer, as shown in chat.</summary>
    public string User => DisplayName;

    /// <summary>How many bits were cheered.</summary>
    public int Amount => Bits;

    /// <summary>The viewer opted out of the leaderboards. A widget that ranks viewers leaves this cheer out.</summary>
    public bool LeaderboardHidden { get; init; }

    /// <summary>What a YouTube Super Chat or Super Sticker cost, as YouTube shows it ("$5.00"). Null for bits and Kicks.</summary>
    public string? AmountDisplay { get; init; }
}

public record RaidAlertDto(
    string FromUserId,
    string FromDisplayName,
    string FromLogin,
    int ViewerCount
)
{
    /// <summary>The name of the channel that raids.</summary>
    public string User => FromDisplayName;

    /// <summary>How many viewers come along with the raid.</summary>
    public int Viewers => ViewerCount;
}

public record ChatClearedDto(string ClearedByUserId, bool KeepsMessages);

public record MessageDeletedDto(
    string MessageId,
    string DeletedByUserId,
    string TargetUserId,
    string DeletedByDisplayName = ""
);

/// <summary>
/// Every message of one viewer was removed. <paramref name="TargetPlatform"/> is the platform
/// <paramref name="TargetUserId"/> belongs to; null means Twitch.
/// </summary>
public record UserMessagesClearedDto(
    string TargetUserId,
    string TargetUserDisplayName,
    string TargetUserLogin,
    string? TargetPlatform = null
);

public record IntegrationEventDto(string Integration);

// ─── Poll alert data DTOs ─────────────────────────────────────────────────────

public record PollChoiceDto(string Id, string Title, int Votes, int ChannelPointsVotes);

public record PollBeganAlertDto(
    string PollId,
    string Title,
    IReadOnlyList<PollChoiceDto> Choices,
    int DurationSeconds,
    DateTimeOffset EndsAt
);

public record PollProgressAlertDto(
    string PollId,
    string Title,
    IReadOnlyList<PollChoiceDto> Choices,
    DateTimeOffset EndsAt
);

public record PollEndedAlertDto(
    string PollId,
    string Title,
    string Status,
    IReadOnlyList<PollChoiceDto> Choices,
    string? WinningChoiceId
);

// ─── Prediction alert data DTOs ───────────────────────────────────────────────

public record PredictionOutcomeDto(
    string Id,
    string Title,
    int ChannelPoints,
    int Users,
    string Color
);

public record PredictionBeganAlertDto(
    string PredictionId,
    string Title,
    IReadOnlyList<PredictionOutcomeDto> Outcomes,
    int WindowSeconds,
    DateTimeOffset LocksAt
);

public record PredictionProgressAlertDto(
    string PredictionId,
    string Title,
    IReadOnlyList<PredictionOutcomeDto> Outcomes,
    DateTimeOffset LocksAt
);

public record PredictionLockedAlertDto(
    string PredictionId,
    string Title,
    IReadOnlyList<PredictionOutcomeDto> Outcomes
);

public record PredictionEndedAlertDto(
    string PredictionId,
    string Title,
    string Status,
    IReadOnlyList<PredictionOutcomeDto> Outcomes,
    string? WinningOutcomeId
);

// ─── Hype train alert data DTOs ───────────────────────────────────────────────

public record HypeTrainContributionDto(
    string UserId,
    string UserLogin,
    string UserDisplayName,
    string Type,
    int Total
);

public record HypeTrainBeganAlertDto(
    string HypeTrainId,
    int Level,
    int Total,
    int Progress,
    int Goal,
    IReadOnlyList<HypeTrainContributionDto> TopContributions,
    DateTimeOffset ExpiresAt
);

public record HypeTrainProgressAlertDto(
    string HypeTrainId,
    int Level,
    int Total,
    int Progress,
    int Goal,
    IReadOnlyList<HypeTrainContributionDto> TopContributions,
    DateTimeOffset ExpiresAt
);

public record HypeTrainEndedAlertDto(
    string HypeTrainId,
    int Level,
    int Total,
    IReadOnlyList<HypeTrainContributionDto> TopContributions,
    DateTimeOffset EndedAt
);

// ─── Shoutout alert data DTOs ─────────────────────────────────────────────────

public record ShoutoutSentAlertDto(string ToUserId, string ToDisplayName);

/// <summary>
/// <paramref name="AvatarUrl"/>/<paramref name="Pronouns"/>/<paramref name="CommunityStanding"/> are additive
/// hub-broadcast-layer enrichment (<c>IHubUserEnricher</c>), keyed off the shouting-out broadcaster's Twitch id
/// — usually null since that broadcaster is rarely also a recorded viewer of this channel.
/// </summary>
public record ShoutoutReceivedAlertDto(
    string FromBroadcasterId,
    string FromBroadcasterDisplayName,
    string FromBroadcasterLogin,
    int ViewerCount,
    string? AvatarUrl = null,
    string? Pronouns = null,
    string? CommunityStanding = null
);

// ─── Ad break alert data DTO ──────────────────────────────────────────────────

public record AdBreakBeganAlertDto(
    int DurationSeconds,
    bool IsAutomatic,
    DateTimeOffset StartedAt,
    string? RequesterUserId,
    string? RequesterDisplayName
);

// ─── Outgoing raid DTOs ───────────────────────────────────────────────────────

/// <summary>The raid that is going out of the channel, or how it just ended.</summary>
/// <param name="Status">"started", "canceled" or "gone".</param>
/// <param name="ToUserId">The Twitch user id of the channel that gets the raid.</param>
/// <param name="ToDisplayName">The name of that channel, as shown in chat.</param>
/// <param name="ToAvatarUrl">Its picture. Null when none is known.</param>
/// <param name="ViewerCount">How many viewers go along. Null until Twitch gives a number.</param>
/// <param name="StartedAt">When the countdown began.</param>
/// <param name="LeavesAt">When the countdown ends. The raid can leave a little later.</param>
/// <param name="ShowUntil">After this moment there is nothing to show any more.</param>
public record OutgoingRaidDto(
    string Status,
    string ToUserId,
    string ToDisplayName,
    string? ToAvatarUrl,
    int? ViewerCount,
    DateTimeOffset StartedAt,
    DateTimeOffset LeavesAt,
    DateTimeOffset ShowUntil
);

/// <summary>The outgoing raid changed; the raid itself is read with <c>GET live-ops/raids</c>.</summary>
public record OutgoingRaidChangedDto(string Status);

// ─── Stream, goal and charity alert data DTOs ─────────────────────────────────

public record StreamOnlineAlertDto(
    string Title,
    string GameName,
    DateTimeOffset StartedAt,
    string Provider
);

public record StreamOfflineAlertDto(DateTimeOffset? StreamStartedAt, string Provider);

public record GoalAlertDto(string Title, string GoalType, int CurrentAmount, int TargetAmount);

public record CharityAlertDto(string Title);

// ─── Shield mode alert data DTOs ──────────────────────────────────────────────

public record ShieldModeBeganAlertDto(
    string ModeratorId,
    string ModeratorDisplayName,
    DateTimeOffset StartedAt
);

public record ShieldModeEndedAlertDto(
    string ModeratorId,
    string ModeratorDisplayName,
    DateTimeOffset EndedAt
);

// ─── Lockdown alert data DTOs (controls are enum names, never people) ─────────

public record LockdownEngagedAlertDto(
    Guid WindowId,
    string Platform,
    string Trigger,
    DateTimeOffset StartedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<string> Engaged,
    IReadOnlyList<string> Unavailable,
    IReadOnlyList<string> ApplyFailed
);

public record LockdownExtendedAlertDto(Guid WindowId, string Platform, DateTimeOffset ExpiresAt);

public record LockdownRestoredAlertDto(
    Guid WindowId,
    string Platform,
    DateTimeOffset RestoredAt,
    IReadOnlyList<string> Restored
);

public record LockdownRestoreFailedAlertDto(
    Guid WindowId,
    string Platform,
    IReadOnlyList<string> Failed
);

// ─── Moderator / VIP role change alert DTO ────────────────────────────────────

/// <summary>
/// Shared shape for moderator and VIP role grants/revocations (identical fields on all four events).
/// <paramref name="AvatarUrl"/>/<paramref name="Pronouns"/>/<paramref name="CommunityStanding"/> are additive
/// hub-broadcast-layer enrichment (<c>IHubUserEnricher</c>).
/// </summary>
public record RoleChangedAlertDto(
    string UserId,
    string UserDisplayName,
    string UserLogin,
    string? AvatarUrl = null,
    string? Pronouns = null,
    string? CommunityStanding = null
);

// ─── Outbound webhook delivery alert DTOs (S099-ATTEMPTED-EVENTS-CONSUMED) ────

/// <summary>A failed or dead-lettered outbound webhook delivery attempt — the states an operator needs to notice.</summary>
public record WebhookDeliveryAttemptFailedAlertDto(
    string OutboundEndpointId,
    string WebhookMessageId,
    int Attempt,
    string Status,
    int? ResponseCode,
    DateTime? NextRetryAt
);

/// <summary>An outbound webhook endpoint was auto-disabled after too many consecutive delivery failures.</summary>
public record WebhookEndpointAutoDisabledAlertDto(
    string OutboundEndpointId,
    int ConsecutiveFailureCount,
    string Reason
);

// ─── AutoMod review queue alert DTOs (S-OWN22) ────────────────────────────────

/// <summary>The AutoMod review queue changed — a message was held, or a held message's review was resolved.</summary>
public record AutoModQueueChangedAlertDto(string MessageId, string UserDisplayName, string Change);
