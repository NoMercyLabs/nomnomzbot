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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Commands.Dtos;

namespace NomNomzBot.Application.Commands.Services;

/// <summary>
/// The canonical event-response catalog: every configurable event type with a ready-to-use default
/// template and the EXACT template variables its trigger source seeds (verified against each handler's
/// <c>BuildVariables</c> — a preset must never advertise a placeholder the event won't fill). The
/// dashboard pre-fills the template input from <see cref="Presets"/>; the lazy per-channel seeding uses
/// <see cref="EventTypes"/>, so the seeded rows and the catalog can never drift apart.
/// </summary>
/// <remarks>
/// The default template is a translation KEY (<see cref="LocalizedText"/>), derived from the event type so it
/// cannot drift from it: <c>channel.follow</c> → <c>eventresponse.preset.channel_follow.template</c>. The
/// English and Dutch sentences live exclusively in the dashboard's <c>strings.xml</c> / <c>values-nl/</c>
/// (S-SCHEMA-I18N-redesign); this assembly carries no user-facing prose.
/// </remarks>
public static class EventResponsePresetCatalog
{
    private static readonly string[] SupporterVariables =
    [
        "user",
        "supporter.name",
        "supporter.kind",
        "supporter.amount",
        "supporter.currency",
        "supporter.tier",
        "supporter.quantity",
        "supporter.message",
    ];

    /// <summary>
    /// The viewer's platform, seeded by the events that carry a provider and a known viewer
    /// (<c>TemplateSubject.SeedUserPlatform</c>): follow, subscribe, resub, gift, gift received and cheer. The
    /// <c>platform.user*</c> helpers read it, so they are declared for exactly these events.
    /// </summary>
    private static readonly string[] ViewerPlatformVariables = ["user.provider"];

    /// <summary>Ordered as the event-responses page groups them: Twitch alerts, stream lifecycle, engagement, supporters.</summary>
    public static IReadOnlyList<EventResponsePresetDto> Presets { get; } =
    [
        Preset(
            "channel.follow",
            ["user", "user.id", "user.name", .. ViewerPlatformVariables, "followed_at"]
        ),
        Preset("channel.subscribe", ["user", "user.id", .. ViewerPlatformVariables, "tier"]),
        Preset(
            "channel.subscription.message",
            [
                "user",
                "user.id",
                .. ViewerPlatformVariables,
                "tier",
                "months",
                "streak",
                "message",
                "also_said",
            ]
        ),
        Preset(
            "channel.subscription.gift",
            ["user", "user.id", .. ViewerPlatformVariables, "tier", "count", "anonymous"]
        ),
        // A gift batch from an anonymous gifter — the wording differs, so it is its own response.
        Preset("channel.subscription.gift.anonymous", ["user", "tier", "count", "anonymous"]),
        // One gift RECIPIENT paired with their gifter — {user} is the recipient, {gifter} who gave the sub.
        Preset(
            "channel.subscription.gift.received",
            ["user", "user.id", "gifter", "gifter.id", "tier", "anonymous"]
        ),
        Preset(
            "channel.subscription.gift.received.anonymous",
            ["user", "user.id", "tier", "anonymous"]
        ),
        Preset(
            "channel.cheer",
            [
                "user",
                "user.id",
                .. ViewerPlatformVariables,
                "bits",
                "amount",
                "currency",
                "message",
                "also_said",
                "anonymous",
            ]
        ),
        Preset("channel.raid", ["user", "user.id", "user.name", "viewers"]),
        Preset(
            "channel.poll.end",
            [
                "poll.title",
                "poll.status",
                "poll.winner",
                "poll.winner.votes",
                "poll.winner.percentage",
                "poll.outcome",
                "poll.results",
            ]
        ),
        Preset("channel.poll.begin", ["poll.id", "poll.title", "poll.duration", "poll.choices"]),
        Preset(
            "channel.prediction.begin",
            ["prediction.id", "prediction.title", "prediction.window", "prediction.outcomes"]
        ),
        Preset(
            "channel.prediction.lock",
            ["prediction.id", "prediction.title", "prediction.total_points"]
        ),
        Preset(
            "channel.prediction.end",
            [
                "prediction.id",
                "prediction.title",
                "prediction.status",
                "prediction.winner",
                "prediction.winner.points",
                "prediction.winner.users",
            ]
        ),
        Preset(
            "channel.hype_train.begin",
            ["hype_train.id", "hype_train.level", "hype_train.total", "hype_train.goal"]
        ),
        Preset("channel.hype_train.end", ["hype_train.id", "hype_train.level", "hype_train.total"]),
        Preset(
            "channel.channel_points_custom_reward_redemption.add",
            ["user", "user.id", "reward", "reward.id", "redemption.id", "cost", "input"]
        ),
        // Reward state transitions — derived by RewardLifecycleHandler from the custom-reward.update feed
        // (old locally-synced state vs the incoming Twitch state; only actual flips fire).
        Preset("reward.paused", ["reward", "reward.id", "cost"]),
        Preset("reward.resumed", ["reward", "reward.id", "cost"]),
        Preset("reward.enabled", ["reward", "reward.id", "cost"]),
        Preset("reward.disabled", ["reward", "reward.id", "cost"]),
        // Ad breaks — {user} is the requester (empty on an automatic break).
        Preset("channel.ad_break.begin", ["user", "user.id", "ad.duration", "ad.automatic"]),
        // The break is over — the end line goes out once the break's duration passed.
        Preset("channel.ad_break.end", ["ad.duration"]),
        // The warning about 3 minutes before the next ad — {ad.when} reads "in ~3 minutes", {ad.seconds} is the length.
        Preset("channel.ad_break.upcoming", ["ad.when", "ad.seconds"]),
        // A new clip made while the channel is live — {clip.creator} made it, {clip.url} is the link.
        Preset("channel.clip.created", ["clip.title", "clip.creator", "clip.url"]),
        // Moderation notices — channel.ban covers bans AND timeouts ({duration} = "permanent" or seconds).
        Preset("channel.ban", ["user", "user.id", "moderator", "reason", "duration"]),
        Preset("channel.unban", ["user", "user.id", "moderator"]),
        // Moderator role notices — {user} is the user who gained or lost the role.
        Preset("channel.moderator.add", ["user", "user.id"]),
        Preset("channel.moderator.remove", ["user", "user.id"]),
        // Outgoing raid (channel.moderate's raid action) — {user} names the TARGET channel being raided.
        Preset("channel.raid.out", ["user", "user.id", "user.name", "viewers"]),
        // The countdown moment, distinct from the executed raid above — same variables, so a response can
        // move between the two without rewriting its template.
        Preset("channel.raid.start", ["user", "user.id", "user.name", "viewers"]),
        Preset("stream.online", ["broadcaster", "title", "game"]),
        Preset("stream.offline", ["broadcaster", "duration"]),
        Preset("engagement.first_time_chatter", ["user", "user.id", "viewer.name"]),
        Preset(
            "engagement.returning_chatter",
            ["user", "user.id", "viewer.name", "engagement.daysSinceLastSeen"]
        ),
        Preset("engagement.watch_streak", ["user", "user.id", "viewer.name", "engagement.streak"]),
        Preset("engagement.session_first_message", ["user", "user.id", "viewer.name"]),
        // Sourced from channel.chat.notification's `modiversary` notice, which carries a typed months count.
        // (Helix Get Moderators genuinely has no granted-at date, but the notice does — the signal exists.)
        Preset(
            "engagement.modiversary",
            ["user", "user.id", "viewer.name", "engagement.months", "engagement.years"]
        ),
        Preset("voice.trigger_fired", ["voice.word", "voice.count", "voice.sticker"]),
        Preset("supporter.tip", SupporterVariables),
        Preset("supporter.membership", SupporterVariables),
        Preset("supporter.merch", SupporterVariables),
        Preset("supporter.charity", SupporterVariables),
        Preset("supporter.any", SupporterVariables),
        // OBS events (obs-control.md §6) — fields arrive as {obs.event.<name>} from the trigger source.
        Preset("obs.CurrentProgramSceneChanged", ["obs.event.type", "obs.event.sceneName"]),
        Preset(
            "obs.StreamStateChanged",
            ["obs.event.type", "obs.event.outputActive", "obs.event.outputState"]
        ),
        Preset(
            "obs.RecordStateChanged",
            ["obs.event.type", "obs.event.outputActive", "obs.event.outputState"]
        ),
        Preset("obs.ReplayBufferSaved", ["obs.event.type", "obs.event.savedReplayPath"]),
        Preset(
            "obs.VendorEvent",
            ["obs.event.type", "obs.event.vendorName", "obs.event.eventType"]
        ),
        // VTube Studio events (vtube-studio.md §4) — fields arrive as {vts.event.<name>}.
        Preset(
            "vts.ModelLoadedEvent",
            ["vts.event.type", "vts.event.modelName", "vts.event.modelID"]
        ),
        Preset(
            "vts.HotkeyTriggeredEvent",
            ["vts.event.type", "vts.event.hotkeyID", "vts.event.hotkeyName"]
        ),
        Preset(
            "vts.ModelClickedEvent",
            ["vts.event.type", "vts.event.modelLoaded", "vts.event.mouseButtonID"]
        ),
    ];

    /// <summary>The configurable event-type keys, in catalog order — the per-channel seeding set.</summary>
    public static IReadOnlyList<string> EventTypes { get; } = [.. Presets.Select(p => p.EventType)];

    /// <summary>The translation key an event type's default template is published under.</summary>
    public static string TemplateKey(string eventType) =>
        $"eventresponse.preset.{eventType.Replace('.', '_')}.template";

    /// <summary>Every event fills <c>{provider}</c>: from the event itself, or else from its channel.</summary>
    private static EventResponsePresetDto Preset(
        string eventType,
        IReadOnlyList<string> variables
    ) => new(eventType, new LocalizedText(TemplateKey(eventType)), [.. variables, "provider"]);
}
