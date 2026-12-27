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

using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Api.Hubs.Dtos;

// ─── Stream / music state ─────────────────────────────────────────────────────

public record StreamStatusDto(
    bool IsLive,
    string? StreamId,
    string? Title,
    string? GameName,
    string? StartedAt
);

/// <summary>Broadcast when the channel's title/category changes (<c>channel.update</c>) — keeps the stream-info card live.</summary>
public record StreamInfoChangedDto(
    string BroadcasterId,
    string BroadcasterDisplayName,
    string Title,
    string GameName
);

/// <summary>
/// <paramref name="IsForecast"/> is true when <paramref name="CurrentTrack"/> is the predicted next song,
/// sent at the moment the playing song should end. The confirmed state follows within about a second.
/// </summary>
public record MusicStateDto(bool IsPlaying, MusicTrackDto? CurrentTrack, bool IsForecast = false);

/// <summary>
/// <paramref name="ProgressMs"/> + <paramref name="ObservedAt"/> are a position anchor (widget-sdk.md
/// §9) — the client extrapolates <c>progressMs + (now - observedAt)</c> while playing instead of
/// expecting a per-second push, so displayed position stays accurate between hub events.
/// </summary>
public record MusicTrackDto(
    string TrackName,
    string Artist,
    string Album,
    string? AlbumArtUrl,
    int DurationMs,
    string Provider,
    int ProgressMs,
    string ObservedAt,
    string? TrackUri = null
);

// ─── Action DTOs ─────────────────────────────────────────────────────────────

/// <summary>
/// <paramref name="TargetDisplayName"/>/<paramref name="TargetAvatarUrl"/>/<paramref name="TargetPronouns"/>/
/// <paramref name="TargetCommunityStanding"/> are additive hub-broadcast-layer enrichment
/// (<c>IHubUserEnricher</c>) for the moderated viewer — null when unavailable.
/// <paramref name="ModeratorDisplayName"/> comes straight off the originating domain event's own
/// <c>ModeratorDisplayName</c> field (<c>moderator_user_name</c> on Twitch ingests) — no extra lookup.
/// <paramref name="Timestamp"/> is the originating event's <c>OccurredAt</c>.
/// <paramref name="BroadcasterId"/> is the channel the action happened in, so a client that watches several
/// channels marks only that channel's lines; blank on payloads built without a channel (widget test samples).
/// <paramref name="TargetPlatform"/> is the platform <paramref name="TargetUserId"/> belongs to; null means Twitch.
/// </summary>
public record ModActionDto(
    string Action,
    string ModeratorId,
    string TargetUserId,
    string? Reason,
    int? DurationSeconds,
    string? TargetDisplayName = null,
    string? TargetAvatarUrl = null,
    string? TargetPronouns = null,
    string? TargetCommunityStanding = null,
    string? ModeratorDisplayName = null,
    DateTimeOffset Timestamp = default,
    string BroadcasterId = "",
    string? TargetPlatform = null
);

/// <summary>
/// One command run. <paramref name="MessageId"/> is the chat message that asked for it, so the dashboard can
/// draw the outcome on that line; empty when no chat message did.
/// </summary>
public record CommandExecutedDto(
    string BroadcasterId,
    string CommandName,
    string TriggeredByUserId,
    bool Succeeded,
    string Timestamp,
    string MessageId,
    string TriggeredByDisplayName,
    CommandOutcomeDto Outcome
);

/// <summary>
/// <paramref name="AvatarUrl"/>/<paramref name="Pronouns"/>/<paramref name="CommunityStanding"/> are additive
/// hub-broadcast-layer enrichment (<c>IHubUserEnricher</c>) for the redeeming viewer — null when unavailable.
/// </summary>
public record RewardRedeemedDto(
    string BroadcasterId,
    string RewardId,
    string RewardTitle,
    string RedemptionId,
    string UserId,
    string UserDisplayName,
    int Cost,
    string? UserInput,
    string Timestamp,
    string? AvatarUrl = null,
    string? Pronouns = null,
    string? CommunityStanding = null,
    // The domain EventId (== the ChannelEvent.Id the activity feed and DashboardController.ReplayActivity
    // both key by) — distinct from RedemptionId (Twitch's own redemption GUID). The live-pushed dashboard
    // row must use THIS as its Replay-button id; RedemptionId never matches a RenderedAlertCapture row.
    string? EventId = null,
    // The redeemer's Twitch chat color, or null when never seen in chat.
    string? UserColor = null
);

/// <summary>
/// Broadcast when a viewer redeems something that is not a custom channel-point reward: an automatic reward
/// (<c>Kind</c> = <c>automatic_reward</c>, <c>Title</c> is Twitch's fixed reward type such as
/// <c>send_highlighted_message</c>, priced in channel points) or a custom Power-up (<c>Kind</c> =
/// <c>custom_power_up</c>, <c>Title</c> is the streamer's Power-up name, priced in Bits). The chat page shows
/// it as a line next to the messages, like Twitch does. <c>CostUnit</c> is <c>channel_points</c> or <c>bits</c>.
/// </summary>
public record RedemptionActivityDto(
    string BroadcasterId,
    string Kind,
    string RedemptionId,
    string Title,
    string UserId,
    string UserLogin,
    string UserDisplayName,
    int Cost,
    string CostUnit,
    string? UserInput,
    string Timestamp,
    // The viewer's Twitch chat color, or null when never seen in chat.
    string? UserColor = null
);

/// <summary>
/// Broadcast when a queued redemption's status changes — fulfilled or canceled — whether the change came from
/// the dashboard's own fulfil/refund button or from Twitch directly (<c>channel_points_custom_reward_redemption.
/// update</c>). Distinct from <see cref="RewardRedeemedDto"/>, which announces the NEW redemption; this is what
/// lets a second open dashboard session drop the row from its pending queue without a poll.
/// </summary>
public record RedemptionStatusChangedDto(
    string BroadcasterId,
    string RedemptionId,
    string RewardId,
    string Status,
    string Timestamp
);

public record PermissionChangedDto(
    string SubjectType,
    string SubjectId,
    string ResourceType,
    string ResourceId,
    int Value
);

/// <summary>
/// Broadcast for reward CONFIG lifecycle (create/update/remove on Twitch) — distinct from
/// <see cref="RewardRedeemedDto"/>, which is a redemption. <paramref name="Action"/> is
/// <c>created</c> / <c>updated</c> / <c>removed</c>; <c>Cost</c>/<c>IsEnabled</c> are <c>null</c> when the
/// source event does not carry them (a removal only carries the reward's id/title).
/// </summary>
public record RewardChangedDto(
    string BroadcasterId,
    string Action,
    string RewardId,
    string Title,
    int? Cost,
    bool? IsEnabled,
    string Timestamp
);

/// <summary>
/// Generic dashboard-refresh signal (E5) for ANY config CRUD mutation (commands, timers, pipelines, TTS config,
/// webhooks, ...). <paramref name="Domain"/> matches the dashboard's config page/query key for that mutation; the
/// receiving client just refetches it. <paramref name="EntityId"/> is the affected row's id, or <c>null</c> for a
/// domain-wide change. <paramref name="Action"/> is <c>created</c> / <c>updated</c> / <c>deleted</c> / <c>toggled</c>.
/// </summary>
public record ConfigChangedDto(
    string BroadcasterId,
    string Domain,
    string? EntityId,
    string Action
);

// ─── Overlay / widget / OBS ──────────────────────────────────────────────────

/// <summary>
/// Pushed to the channel's dashboards when its browser-source bridge fleet changes — a bridge joined/left or the
/// leader moved (obs-control.md §2/§3.3). Lets the OBS page's bridge indicator go live instead of only updating
/// on a manual page reload. <paramref name="InstanceCount"/> is the connected browser-source count;
/// <paramref name="HasLeader"/> is whether one of them executes commands.
/// </summary>
public record ObsBridgeStateDto(
    string BroadcasterId,
    int InstanceCount,
    bool HasLeader,
    string Timestamp
);

/// <summary>
/// Pushed to the channel's dashboards when the OBS WebSocket connection (re)establishes, carrying the
/// REAL current stream/record status read right then — so a session already live/recording when the
/// bot (re)connects is reflected immediately, not only after a future start/stop event (obs-control.md §2).
/// </summary>
public record ObsLiveStateDto(
    string BroadcasterId,
    bool Streaming,
    bool Recording,
    string Timestamp
);

/// <summary>
/// Pushed to the channel's dashboards when the direct VTube Studio connection changes state, so the
/// VTS page shows the new <paramref name="Status"/> (<c>connected</c> or <c>error</c>) live.
/// </summary>
public record VtsStatusDto(string BroadcasterId, string Status, string Timestamp);

/// <summary>
/// Pushed to everyone who runs the channel's dashboard when the platform suspends or reinstates it.
/// <paramref name="Status"/> is <c>active</c>, <c>suspended</c> or <c>platform_banned</c>; the dashboard
/// reloads its channel list, which carries the reason and the date.
/// </summary>
public record ChannelSuspensionChangedDto(
    string BroadcasterId,
    string Status,
    string? Reason,
    string Timestamp
);

/// <summary>
/// Pushed to the channel's dashboards when one piece of live OBS state changes, carrying the new value so
/// the OBS page patches in place without a refetch. <paramref name="Kind"/> names the piece; only its fields are set.
/// </summary>
public record ObsStateChangedDto(
    string BroadcasterId,
    string Kind,
    string? SceneName,
    bool? Active,
    bool? Paused,
    string? InputName,
    bool? Muted,
    double? VolumeDb,
    int? SyncOffsetMs,
    int? SceneItemId,
    bool? Enabled,
    bool? Locked,
    string? SourceName,
    string? FilterName,
    IReadOnlyList<string>? SceneNames,
    string? Name,
    IReadOnlyList<string>? Names,
    string Timestamp
);

public record WidgetEventDto(string WidgetId, string EventType, object? Data, bool IsTest = false);

/// <summary>
/// One event on the generic overlay feed: the canonical <paramref name="Type"/> the overlay filters on, and the
/// event's data as a raw JSON string (<paramref name="Payload"/>) the overlay parses. Kept as a string to stay
/// serializer-agnostic on the wire — the client does a single <c>JSON.parse</c>.
/// </summary>
public record OverlayEventDto(string Type, string Payload);

public record WidgetSettingsDto(string WidgetId, object Settings);

/// <summary>Pushed to a widget's group when its compile-on-save build fails, so a live editor surfaces the error.</summary>
public record WidgetCompileFailedDto(string WidgetId, int VersionNumber, string BuildError);

public record OBSConnectedDto(string BroadcasterId, string Version);

// ─── Hub response DTOs ────────────────────────────────────────────────────────

/// <summary>
/// Outcome of a channel join. <see cref="GrantedClasses"/> lists the push classes the caller actually receives —
/// a class whose read right the caller lacks is left out rather than failing the whole join.
/// </summary>
public record JoinChannelResponse(
    bool Success,
    string? Error,
    StreamStatusDto? StreamStatus,
    IReadOnlyList<string>? GrantedClasses = null
);

public record SendMessageResponse(bool Success, string? Error);

/// <summary>
/// The answer to a send to a Twitch channel off the bot. <paramref name="ErrorCode"/> is the machine-readable
/// failure (<c>missing_scope</c>, <c>no_token</c>, ...); <paramref name="MissingScope"/> names the permission
/// when the code is <c>missing_scope</c>. A client branches on these, never on the English text.
/// </summary>
public record TwitchChatSendResponse(
    bool Success,
    string? Error,
    string? ErrorCode,
    string? MissingScope
);

/// <summary>
/// The answer to opening a Twitch channel's chat. <paramref name="ErrorCode"/> is the machine-readable failure
/// (<c>missing_scope</c>, ...); <paramref name="MissingScope"/> names the permission when the code is
/// <c>missing_scope</c>. A client branches on these, never on the English text.
/// </summary>
public record TwitchChatJoinResponse(
    bool Success,
    string? Error,
    string? ErrorCode,
    string? MissingScope
);

public record ActionResponse(bool Success, string? Error);

/// <summary>
/// The answer to a widget's join. <paramref name="Seed"/> holds the frames the widget's seed provider rebuilt from
/// the true source, oldest first; an SDK that predates it ignores the field.
/// </summary>
public record JoinWidgetResponse(
    bool Success,
    string? Error,
    object? InitialState,
    IReadOnlyList<WidgetSeedFrame>? Seed = null
);

/// <summary>
/// The answer to a widget's <c>InvokeAction</c>. <paramref name="ErrorCode"/> is set when the bot refused to run
/// the action (NOT_FOUND, FORBIDDEN, RATE_LIMITED); a run that started and failed only carries
/// <paramref name="Error"/>. <paramref name="Variables"/> holds the action's outputs, e.g. <c>tts.audioUrl</c>.
/// </summary>
public record WidgetActionResponse(
    bool Success,
    string? Output,
    string? Error,
    string? ErrorCode,
    IReadOnlyDictionary<string, string> Variables
);

// ─── Sound overlay ────────────────────────────────────────────────────────────

/// <summary>Payload the overlay receives to start playback of a clip on its audio bus.</summary>
public record PlaySoundPayload(string PlaybackUrl, int Volume, string? Handle, bool Synced = false);

/// <summary>Payload the overlay receives to stop in-progress clip playback.</summary>
public record StopSoundPayload(string? Handle, bool All);

// ─── TTS overlay (client_edge dispatch) ─────────────────────────────────────────

/// <summary>
/// Server-sent utterance the browser-source widget renders edge-side (tts.md §3.4 <c>client_edge</c> plane) — the
/// server never synthesizes or ships audio bytes; the overlay speaks the text with the resolved provider voice.
/// Owned here (the <c>IOverlayClient</c> contract lives in widgets-overlays); consumed by the TTS dispatcher.
/// </summary>
public record TtsSpeakPayload(
    Guid BroadcasterId,
    string Text,
    string VoiceId,
    string Provider,
    string? CueId,
    TtsSpeakOptions? Options,
    string? Locale = null,
    string? AudioUrl = null,
    bool Synced = false,
    string? SourceMessageId = null,
    string? AuthorUserId = null,
    string? AuthorPlatform = null,
    // The page reports this id when it starts the line, so the bot knows which lines were really heard.
    int? LineId = null
);

/// <summary>
/// Pushed to the audio page to skip, clear, pause or resume the TTS queue. A clear carries
/// <paramref name="ClearId"/>: the page answers with the lines it dropped unheard.
/// </summary>
public record TtsQueueControlPayload(string Action, Guid? ClearId = null);

/// <summary>Optional prosody overrides for a client-edge utterance (all null = provider defaults).</summary>
public record TtsSpeakOptions(double? Rate, double? Pitch, double? Volume);

// ─── Moderation retraction overlay (widgets-overlays.md §2a) ────────────────────

/// <summary>
/// Pushed to every overlay connection for the channel when moderation removes the content's source —
/// a deleted message (<see cref="SourceMessageId"/>) or everything from one author (<see cref="AuthorUserId"/>,
/// timeout/ban/nuke). <see cref="AuthorUserId"/> is the platform-native author id — the same id a widget
/// already attached to what it rendered — not a resolved local user id. <see cref="AuthorPlatform"/> is the
/// platform that id belongs to: two people can have the same id on two platforms. Null means Twitch.
/// </summary>
public record RetractPayload(
    Guid BroadcasterId,
    string? SourceMessageId,
    string? AuthorUserId,
    string Reason,
    string? AuthorPlatform = null
);
