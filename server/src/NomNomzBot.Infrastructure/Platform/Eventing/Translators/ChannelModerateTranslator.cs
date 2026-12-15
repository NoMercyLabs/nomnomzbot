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

using System.Text.Json;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Platform.Eventing.Translators;

/// <summary>
/// Translates <c>channel.moderate</c> (v2) into a single general <see cref="ModerationActionTakenEvent"/>. This
/// is the catch-all moderation feed: every payload carries the <c>moderator_user_*</c> fields plus an
/// <c>action</c> string (<c>ban</c>, <c>timeout</c>, <c>unban</c>, <c>delete</c>, <c>clear</c>, <c>emoteonly</c>,
/// <c>followers</c>, <c>slow</c>, <c>subscribers</c>, <c>raid</c>, <c>unraid</c>, <c>mod</c>, <c>unmod</c>,
/// <c>vip</c>, <c>unvip</c>, <c>warn</c>, …) and, for actions that target a chatter, ONE nested object named
/// after the action (e.g. the <c>ban</c> action carries a <c>ban</c> object with <c>user_id</c>/<c>user_login</c>/
/// <c>user_name</c>). Rather than enumerate all ~40 actions as distinct events, this maps the common envelope
/// (<c>action</c> + moderator) and, when the action's nested object names a target chatter, lifts that target
/// user and any nested <c>reason</c> into the event. Actions with no target (settings toggles like
/// <c>emoteonly</c>/<c>slow</c>) publish with an empty <see cref="ModerationActionTakenEvent.TargetUserId"/>.
/// </summary>
public sealed class ChannelModerateTranslator(IEventBus bus, TimeProvider clock)
    : EventSubEventTranslator(bus, clock)
{
    public override string SubscriptionType => "channel.moderate";

    public override async Task TranslateAsync(
        EventSubNotification notification,
        CancellationToken ct = default
    )
    {
        JsonElement payload = notification.Event;
        string action = payload.GetRequiredString("action");

        // The action-specific detail object is named after the action itself (the `ban` action carries a `ban`
        // object, `warn` a `warn` object, …). When present it names the affected chatter and may carry a reason;
        // settings-only actions have no such object, so the target degrades to empty.
        JsonElement? detail = payload.GetObject(DetailObjectName(action));

        ModerationActionTakenEvent moderated = new()
        {
            BroadcasterId = notification.BroadcasterId,
            OccurredAt = Clock.GetUtcNow(),
            ChannelId = notification.TwitchBroadcasterUserId,
            ModeratorId = payload.GetRequiredString("moderator_user_id"),
            ActionType = action,
            TargetUserId = detail?.GetRequiredString("user_id") ?? string.Empty,
            Reason = detail?.GetString("reason"),
            // channel.chat.message_delete never names the moderator; this feed does (see ModerationDeleteBroadcastHandler).
            ModeratorDisplayName = payload.GetString("moderator_user_name") ?? string.Empty,
            MessageId = action == "delete" ? detail?.GetString("message_id") : null,
            DetailSeconds = DetailSecondsOf(action, detail),
            DetailText = DetailTextOf(action, detail),
        };

        await PublishAsync(moderated, ct);

        // The `raid` action fires when the raid is STARTED — the countdown is running and the broadcaster
        // can still cancel. It used to be published as OutgoingRaidEvent, i.e. as though the raid had
        // happened, which is why a raid pipeline that stops the stream ended the broadcast at the start of
        // the countdown. The executed raid now comes from the from_-keyed channel.raid subscription
        // (ChannelRaidTranslator); this stays as the distinct "it is beginning" signal.
        if (action == "raid" && detail is { } raid)
        {
            OutgoingRaidStartedEvent starting = new()
            {
                BroadcasterId = notification.BroadcasterId,
                OccurredAt = Clock.GetUtcNow(),
                ToUserId = raid.GetRequiredString("user_id"),
                ToDisplayName = raid.GetRequiredString("user_name"),
                ToLogin = raid.GetRequiredString("user_login"),
                ViewerCount = raid.GetInt("viewer_count"),
            };
            await PublishAsync(starting, ct);
        }
    }

    /// <summary>
    /// The name of the payload object that carries an action's detail. Most actions name it after themselves;
    /// the unban-request and term-list actions share one object each.
    /// </summary>
    private static string DetailObjectName(string action) =>
        action switch
        {
            "approve_unban_request" or "deny_unban_request" => "unban_request",
            "add_blocked_term"
            or "add_permitted_term"
            or "remove_blocked_term"
            or "remove_permitted_term" => "automod_terms",
            _ => action,
        };

    /// <summary>The length an action carries, in seconds: a timeout's remaining time, the slow-mode wait or the follower-only age.</summary>
    private int? DetailSecondsOf(string action, JsonElement? detail) =>
        action switch
        {
            "timeout" when detail?.GetDateTimeOffset("expires_at") is { } expiresAt => Math.Max(
                0,
                (int)(expiresAt - Clock.GetUtcNow()).TotalSeconds
            ),
            "slow" when detail is { } slow => slow.GetInt("wait_time_seconds"),
            "followers" when detail is { } followers => followers.GetInt("follow_duration_minutes")
                * 60,
            _ => null,
        };

    /// <summary>The free text an action carries: the blocked or permitted terms, or the moderator's note on an unban request.</summary>
    private static string? DetailTextOf(string action, JsonElement? detail) =>
        action switch
        {
            "add_blocked_term"
            or "add_permitted_term"
            or "remove_blocked_term"
            or "remove_permitted_term" => TermsOf(detail),
            "approve_unban_request" or "deny_unban_request" => detail?.GetString(
                "moderator_message"
            ),
            _ => null,
        };

    private static string? TermsOf(JsonElement? detail)
    {
        if (
            detail is not { } terms
            || !terms.TryGetProperty("terms", out JsonElement list)
            || list.ValueKind != JsonValueKind.Array
        )
            return null;

        return string.Join(", ", list.EnumerateArray().Select(term => term.GetString()));
    }
}
