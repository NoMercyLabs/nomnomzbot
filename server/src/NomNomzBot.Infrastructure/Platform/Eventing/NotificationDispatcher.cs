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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.EventStore;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Twitch.Events;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// Turns one raw EventSub notification into a journaled, deduped, fanned-out fact (twitch-eventsub §3.4). It
/// routes by <c>subscription_type</c>, persists the raw event payload (so no event is ever lost — even before
/// its translator exists), then fans out to the strongly-typed per-topic domain event(s) via the matching
/// <see cref="IEventSubEventTranslator"/> resolved from <see cref="IEventSubTranslatorRegistry"/> (§3.7). The
/// typed publish rides the same <see cref="IEventBus"/>, so the journaling decorator records the derived domain
/// event(s) too (the raw <c>eventsub</c> row is the replay source; the derived <c>domain</c> rows feed live
/// handlers and projections — both by design).
/// <para>
/// Dedupe is the journal's <c>Unique(EventId)</c>: the message-id derives the <c>EventId</c> via UUIDv5
/// (<see cref="EventSubMessageId"/>), so a redelivery resolves to the already-stored row and consumes no new
/// stream position. The pre-check makes the duplicate observable (<c>WasDuplicate</c>) without a second append,
/// and the typed fan-out runs on the genuinely-new path only (a redelivery already fanned out the first time).
/// </para>
/// <para>
/// That message-id dedupe cannot see the same real-world event delivered under TWO DIFFERENT message ids. The
/// dominant cause is this project's own zero-downtime deploy (<c>scripts/switchover.ps1</c>): the incoming
/// colour is started and waits (up to its ready-timeout, plus a drain window) WHILE the outgoing colour keeps
/// serving, so for that overlap TWO PROCESSES both hold a live EventSub session and both receive the same
/// event under their own message id — on every deploy, not as a rare edge. A single-process WebSocket
/// reconnect can produce the same shape too (Twitch keeps a dying session's subscriptions alive for ~1 minute).
/// <see cref="IDuplicateNotificationSuppressor"/> is the second guard: a genuinely-new message-id still gets
/// journaled (the raw delivery is always a truthful record), but the typed fan-out is skipped when the
/// (broadcaster, subscription type, raw payload) triple was already claimed — by THIS process or the other
/// live colour, since the claim is persisted in the shared database, not an in-process cache — inside
/// <see cref="SemanticDedupeWindow"/>. A legitimate repeat carries different payload bytes (a chat message's
/// own <c>message_id</c>, a follow's <c>followed_at</c>, …) and is never suppressed.
/// </para>
/// </summary>
public sealed class NotificationDispatcher : INotificationDispatcher
{
    // scripts/switchover.ps1's default -ReadyTimeoutSec (120s) plus its -DrainSec (35s) bounds how long the
    // outgoing colour can legitimately still be live-and-subscribed once the incoming colour is also up — a
    // slow-but-healthy deploy can duplicate-deliver across that whole span, not just a few seconds of it. A
    // single-process WebSocket reconnect's ~1-minute stale-session grace fits comfortably inside the same
    // window. Generous on purpose: the cost of missing a genuine duplicate (two chat messages) outweighs the
    // cost of the window, which only matters for a topic whose payload carries no per-occurrence field at all
    // (most do) AND which legitimately repeats byte-for-byte inside 5 minutes (rare).
    private static readonly TimeSpan SemanticDedupeWindow = TimeSpan.FromMinutes(5);

    private readonly IEventJournal _journal;
    private readonly IEventBus _eventBus;
    private readonly IEventSubTranslatorRegistry _translators;
    private readonly IDuplicateNotificationSuppressor _duplicateSuppressor;
    private readonly TimeProvider _clock;
    private readonly ILogger<NotificationDispatcher> _logger;
    private readonly IViewerTextSpamGate? _spamGate;

    public NotificationDispatcher(
        IEventJournal journal,
        IEventBus eventBus,
        IEventSubTranslatorRegistry translators,
        IDuplicateNotificationSuppressor duplicateSuppressor,
        TimeProvider clock,
        ILogger<NotificationDispatcher> logger,
        IViewerTextSpamGate? spamGate = null
    )
    {
        _spamGate = spamGate;
        _journal = journal;
        _eventBus = eventBus;
        _translators = translators;
        _duplicateSuppressor = duplicateSuppressor;
        _clock = clock;
        _logger = logger;
    }

    public async Task<Result<NotificationDispatchResult>> DispatchAsync(
        EventSubNotification notification,
        CancellationToken ct = default
    )
    {
        Guid eventId = EventSubMessageId.ForMessageId(notification.MessageId);

        // Dedupe: a redelivery of the same message-id maps to the same EventId — the journal already has it.
        Result<EventRecord> existing = await _journal.GetByEventIdAsync(eventId, ct);
        if (existing.IsSuccess)
        {
            await PublishJournaledAsync(notification, existing.Value, wasDuplicate: true, ct);
            return Result.Success(
                new NotificationDispatchResult(eventId, existing.Value.StreamPosition, true)
            );
        }

        // Journal the raw event payload, typed by subscription_type + version. The append is itself idempotent
        // on EventId, so a concurrent redelivery still collapses to one row (returned without a new position).
        AppendEventRequest append = new(
            EventId: eventId,
            BroadcasterId: notification.BroadcasterId,
            EventType: notification.SubscriptionType,
            EventVersion: ParseVersion(notification.SubscriptionVersion),
            Source: "eventsub",
            PayloadJson: notification.Event.GetRawText(),
            MetadataJson: BuildMetadata(notification),
            OccurredAt: notification.MessageTimestamp.UtcDateTime,
            ActorExternalUserId: notification.TwitchBroadcasterUserId,
            ActorProvider: "twitch"
        );

        Result<EventRecord> appended = await _journal.AppendAsync(append, ct);
        if (appended.IsFailure)
        {
            _logger.LogError(
                "EventSub dispatch: journal append failed for {Type} ({Code})",
                notification.SubscriptionType,
                appended.ErrorCode
            );
            return Result.Failure<NotificationDispatchResult>(
                appended.ErrorMessage!,
                appended.ErrorCode,
                appended.ErrorDetail
            );
        }

        // We reached the append because the pre-check found no existing row, so this is genuinely a new
        // message-id. (A concurrent redelivery of the SAME message-id is still safe: the journal's
        // Unique(EventId) collapses it to one row; the next delivery's pre-check then observes it as the
        // duplicate.) That does not yet rule out a semantic duplicate — the same real-world event delivered
        // under a DIFFERENT message-id (S-DUPE) — so claim the (broadcaster, type, payload) triple before
        // fanning out; a second claim within the window skips fan-out but the row above still journals the
        // genuine wire delivery.
        bool claimedFirst = await _duplicateSuppressor.TryClaimAsync(
            notification.BroadcasterId,
            notification.SubscriptionType,
            notification.Event.GetRawText(),
            _clock.GetUtcNow(),
            SemanticDedupeWindow,
            ct
        );
        bool semanticDuplicate = !claimedFirst;

        if (semanticDuplicate)
            _logger.LogInformation(
                "EventSub dispatch: suppressed a semantic duplicate of {Type} for {Broadcaster} "
                    + "(message-id {MessageId} — same event, different delivery)",
                notification.SubscriptionType,
                notification.BroadcasterId,
                notification.MessageId
            );
        else
            await FanOutTypedAsync(notification, ct);

        await PublishJournaledAsync(
            notification,
            appended.Value,
            wasDuplicate: semanticDuplicate,
            ct
        );

        return Result.Success(
            new NotificationDispatchResult(
                eventId,
                appended.Value.StreamPosition,
                WasDuplicate: semanticDuplicate
            )
        );
    }

    /// <summary>
    /// Resolves the translator for the notification's subscription type and lets it publish the typed domain
    /// event(s). Unknown types (no translator yet) are a no-op — the raw event is already journaled. A translator
    /// fault is isolated and logged: a single malformed payload never fails the dispatch or the journal append.
    /// </summary>
    private async Task FanOutTypedAsync(EventSubNotification notification, CancellationToken ct)
    {
        if (
            !_translators.TryGet(
                notification.SubscriptionType,
                out IEventSubEventTranslator? translator
            )
        )
            return;

        try
        {
            ViewerTextEntry? viewerText = EventSubViewerText.TryRead(notification);
            if (
                viewerText is not null
                && _spamGate is not null
                && await _spamGate.BlocksAsync(viewerText, ct)
            )
            {
                _logger.LogWarning(
                    "EventSub {Type} for {Broadcaster} carried spam text — nothing of it ran",
                    notification.SubscriptionType,
                    notification.BroadcasterId
                );
                return;
            }

            await translator.TranslateAsync(notification, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "EventSub typed fan-out failed for {Type}",
                notification.SubscriptionType
            );
        }
    }

    private Task PublishJournaledAsync(
        EventSubNotification notification,
        EventRecord record,
        bool wasDuplicate,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new EventSubNotificationJournaledEvent
            {
                BroadcasterId = notification.BroadcasterId,
                JournalEventId = record.EventId,
                StreamPosition = record.StreamPosition,
                EventType = notification.SubscriptionType,
                WasDuplicate = wasDuplicate,
                OccurredAt = _clock.GetUtcNow(),
            },
            ct
        );

    private static int ParseVersion(string version) =>
        int.TryParse(version, out int parsed) ? parsed : 1;

    private static string BuildMetadata(EventSubNotification notification) =>
        $$"""
        {"message_id":{{Quote(notification.MessageId)}},"subscription_type":{{Quote(
            notification.SubscriptionType
        )}},"subscription_version":{{Quote(notification.SubscriptionVersion)}}}
        """;

    private static string Quote(string value) => Newtonsoft.Json.JsonConvert.ToString(value);
}
