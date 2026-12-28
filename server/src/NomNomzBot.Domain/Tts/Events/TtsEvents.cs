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

namespace NomNomzBot.Domain.Tts.Events;

// DomainEventBase is a class, so these are sealed CLASSES. BroadcasterId (the tenant) is inherited.

/// <summary>
/// A TTS utterance was synthesized and dispatched to the overlay to play (tts.md §2/§3.4). Carries the spoken
/// text + the resolved voice/provider + character count for the activity feed and the usage ledger's consumers.
/// </summary>
public sealed class TtsUtteranceDispatchedEvent : DomainEventBase
{
    /// <summary>The text that is spoken.</summary>
    public required string Text { get; init; }

    /// <summary>The id of the voice that speaks the text.</summary>
    public required string VoiceId { get; init; }

    /// <summary>The text-to-speech service that makes the voice, as text.</summary>
    public required string Provider { get; init; }

    /// <summary>How many characters the text has.</summary>
    public required int CharacterCount { get; init; }

    /// <summary>How long the speech lasts, in milliseconds. This is 0 when the length is not known.</summary>
    public required int DurationMs { get; init; }

    /// <summary>The requesting viewer's raw platform id (empty for a system/timer-triggered utterance).</summary>
    public required string RequestedByTwitchUserId { get; init; }

    /// <summary>The platform the requester's id belongs to: <c>twitch</c>, <c>kick</c> or <c>youtube</c>.</summary>
    public string RequesterPlatform { get; init; } = "twitch";

    /// <summary>Which dispatch plane carried the utterance (tts.md §3.4): <c>self_host</c> | <c>byok</c>.</summary>
    public required string DispatchMode { get; init; }

    /// <summary>Content-addressed hash of the server-synthesized audio; <c>null</c> on the client-edge plane (no server audio).</summary>
    public string? ContentHash { get; init; }

    /// <summary>
    /// The audio itself, as a <c>data:</c> URI, on the <c>self_host</c>/<c>byok</c> planes. The dedicated
    /// TTS overlay widget queues and plays this so back-to-back utterances speak in order instead of overlapping.
    /// It is live-only: the event journal skips it (about 90 KB a row), the text and voice stay in the row.
    /// </summary>
    [Newtonsoft.Json.JsonIgnore]
    public string? AudioUrl { get; init; }

    /// <summary>
    /// The activity-feed row id (a <c>DomainEventBase.EventId</c>) of the PAID channel event whose pipeline
    /// action chain fired this utterance (e.g. a reward redemption whose actions include <c>play_tts</c>) —
    /// lets <c>TtsSpeakBroadcastHandler</c> write a <c>RenderedAlertCapture</c> row that correlates back to
    /// that event for Replay. <c>null</c> for a standalone chat-triggered utterance (a
    /// free <c>!tts</c> command never logs a ChannelEvent, so there is genuinely nothing to correlate).
    /// </summary>
    public string? ChannelEventId { get; init; }

    /// <summary>The id of the spoken-history row (<c>TtsUsageRecord</c>) written for this utterance; <c>null</c> when none was written.</summary>
    public int? UsageRecordId { get; init; }

    /// <summary>The platform id of the chat message the line reads, so deleting that message stops it; <c>null</c> when no message triggered it.</summary>
    public string? SourceMessageId { get; init; }

    /// <summary>The channel whose chat the line came from, when that is a linked chat; <c>null</c> when it is the speaking channel.</summary>
    [NotExposed]
    public Guid? OriginChannelId { get; init; }
}

/// <summary>
/// A TTS request was refused before any audio played (tts.md §3.4) — the channel has TTS disabled, the text
/// exceeded the character cap, or it was empty. Truthful: nothing was synthesized or charged.
/// </summary>
public sealed class TtsUtteranceRejectedEvent : DomainEventBase
{
    /// <summary><c>disabled</c> | <c>too_long</c> | <c>empty</c> | <c>empty_after_censor</c> | <c>bannable_speech</c> | <c>no_voice</c> | <c>synthesis_failed</c>.</summary>
    public required string Reason { get; init; }

    /// <summary>The Twitch user id of the viewer who asked for the speech, a number as text.</summary>
    public required string RequestedByTwitchUserId { get; init; }

    /// <summary>The platform the requester's id belongs to: <c>twitch</c>, <c>kick</c> or <c>youtube</c>.</summary>
    public string RequesterPlatform { get; init; } = "twitch";
}

/// <summary>
/// A TTS utterance was held for moderator approval instead of being spoken immediately (tts.md P.1a) — the channel
/// runs with <c>ModApprovalRequired</c>. Carries the queue entry id and the raw text for the activity feed / a live
/// moderator-queue push.
/// </summary>
public sealed class TtsUtteranceQueuedEvent : DomainEventBase
{
    /// <summary>The id of the waiting entry.</summary>
    public required Guid QueueEntryId { get; init; }

    /// <summary>The text as the viewer wrote it, before any word filter.</summary>
    public required string OriginalText { get; init; }

    /// <summary>True when the word filter changed the text.</summary>
    public required bool WasCensored { get; init; }

    /// <summary>The Twitch user id of the viewer who asked for the speech, a number as text.</summary>
    public required string RequestedByTwitchUserId { get; init; }

    /// <summary>The platform the requester's id belongs to: <c>twitch</c>, <c>kick</c> or <c>youtube</c>.</summary>
    public string RequesterPlatform { get; init; } = "twitch";
}

/// <summary>
/// A moderator approved or rejected a queued TTS utterance (tts.md P.1a). On approval the utterance is then
/// synthesized and dispatched (a separate <see cref="TtsUtteranceDispatchedEvent"/> fires); on rejection nothing
/// is spoken.
/// </summary>
public sealed class TtsUtteranceReviewedEvent : DomainEventBase
{
    /// <summary>The id of the waiting entry.</summary>
    public required Guid QueueEntryId { get; init; }

    /// <summary>The id of the user who reviewed the entry.</summary>
    public required Guid ReviewedByUserId { get; init; }

    /// <summary><c>approved</c> | <c>rejected</c>.</summary>
    public required string Decision { get; init; }
}

public sealed class TtsBudgetWarningEvent : DomainEventBase
{
    /// <summary>The provider whose monthly budget crossed a threshold.</summary>
    public required string Provider { get; init; }

    /// <summary>The named share, or null for the whole provider budget.</summary>
    public string? Share { get; init; }

    /// <summary>The crossed percentage: 80 or 100.</summary>
    public required int ThresholdPercent { get; init; }

    /// <summary>The budget limit in characters.</summary>
    public required int MonthlyCharacters { get; init; }

    /// <summary>Characters spoken this month after the crossing line.</summary>
    public required int UsedCharacters { get; init; }
}
