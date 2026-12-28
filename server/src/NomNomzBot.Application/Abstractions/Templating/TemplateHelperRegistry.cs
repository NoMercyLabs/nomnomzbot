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
using NomNomzBot.Application.Commands.Services;

namespace NomNomzBot.Application.Abstractions.Templating;

/// <summary>
/// The MACHINE-READABLE, single source of truth for every helper key <see cref="TemplateResolver"/>
/// can resolve (S042). Drives the <c>GET /api/v1/templates/helpers</c> endpoint and save-time
/// validation (<c>ITemplateHelperValidator</c>) — never maintained as a second, independent list:
/// <c>TemplateHelperCoverageTests</c> structurally enumerates both this registry and the resolver's
/// source and fails the build the moment they diverge.
/// </summary>
public static class TemplateHelperRegistry
{
    // Pipeline belongs in EVERY set below: a pipeline can be bound to a chat-command trigger, an
    // EventSub trigger or a timer, so it gets the union of what those surfaces can use (see
    // TemplateHelperContext.Pipeline). Omitting it here does not merely narrow the palette — it makes
    // save-time validation REJECT a valid `{user.name}` in a pipeline, which is worse than no
    // validation at all, because it blocks correct work rather than allowing incorrect work.
    private static readonly TemplateHelperContext[] AllContexts =
    [
        TemplateHelperContext.Command,
        TemplateHelperContext.EventResponse,
        TemplateHelperContext.Timer,
        TemplateHelperContext.Pipeline,
        TemplateHelperContext.Discord,
        TemplateHelperContext.Webhook,
    ];

    /// <summary>Discord-only seed aliases (discord.md §3.2/§3.4): supplied directly by the trigger
    /// handlers (<c>DiscordGoLiveNotificationHandler</c>, <c>SendDiscordNotificationAction</c>) as
    /// seed variables, never resolved by <see cref="TemplateResolver"/> itself.</summary>
    private static readonly TemplateHelperContext[] DiscordOnly = [TemplateHelperContext.Discord];

    /// <summary>Playlist-add (<c>!banger</c>) seed aliases: supplied directly by
    /// <c>PlaylistAddAction</c> for its own <c>message</c> field, never resolved by
    /// <see cref="TemplateResolver"/> itself — only meaningful on that action's templated field.</summary>
    private static readonly TemplateHelperContext[] PlaylistAddOnly =
    [
        TemplateHelperContext.Pipeline,
    ];

    /// <summary>Seeded by <c>song_request_favorite</c> for the steps that follow it in the same pipeline —
    /// there is no other way to produce them, so they are meaningless outside one.</summary>
    private static readonly TemplateHelperContext[] SongRequestFavoriteOnly =
    [
        TemplateHelperContext.Pipeline,
    ];

    /// <summary>Seeded by a store purchase for the command or pipeline that the bought item starts.</summary>
    private static readonly TemplateHelperContext[] CatalogPurchaseOnly =
    [
        TemplateHelperContext.Command,
        TemplateHelperContext.Pipeline,
    ];

    private static readonly TemplateHelperContext[] TriggerContexts =
    [
        TemplateHelperContext.Command,
        TemplateHelperContext.EventResponse,
        TemplateHelperContext.Pipeline,
        TemplateHelperContext.Webhook,
    ];

    /// <summary>
    /// Read-only channel and stream info: <see cref="AllContexts"/> plus a viewer's own text. A helper joins this
    /// set only when it writes nothing and reads nothing private to the channel.
    /// </summary>
    private static readonly TemplateHelperContext[] ViewerInfoContexts =
    [
        .. AllContexts,
        TemplateHelperContext.Viewer,
    ];

    /// <summary>
    /// The viewer's own fields (<c>user.*</c>): <see cref="TriggerContexts"/> plus a viewer's own text. In the
    /// viewer surface they read the viewer who typed the text, never another viewer.
    /// </summary>
    private static readonly TemplateHelperContext[] ViewerOwnContexts =
    [
        .. TriggerContexts,
        TemplateHelperContext.Viewer,
    ];

    /// <summary>Helpers that need command arguments — a command trigger, or a pipeline bound to one.</summary>
    private static readonly TemplateHelperContext[] CommandArgContexts =
    [
        TemplateHelperContext.Command,
        TemplateHelperContext.Pipeline,
    ];

    /// <summary>Seeded directly by an EventSub/webhook-ingest handler's <c>BuildVariables</c> (ad breaks,
    /// moderation, subscriptions, cheers, raids, redemptions, reward lifecycle, stream lifecycle,
    /// engagement, supporter events) — every one of these fires only through
    /// <see cref="TemplateHelperContext.EventResponse"/> or a pipeline bound to that EventSub trigger,
    /// never a chat command, timer, Discord notification, or webhook body.</summary>
    private static readonly TemplateHelperContext[] EventSourceOnlyContexts =
    [
        TemplateHelperContext.EventResponse,
        TemplateHelperContext.Pipeline,
    ];

    /// <summary>Event values a Discord trigger handler also seeds (<c>DiscordTriggerNotificationHandler</c>):
    /// the same meaning as on the EventSub trigger, so one entry per key covers both.</summary>
    private static readonly TemplateHelperContext[] EventSourceAndDiscordContexts =
    [
        TemplateHelperContext.EventResponse,
        TemplateHelperContext.Pipeline,
        TemplateHelperContext.Discord,
    ];

    /// <summary>Bare stream-identity keys ("broadcaster"/"title"/"game") shared verbatim by the Discord
    /// go-live seed aliases AND <c>ChannelOnlineHandler</c>/<c>ChannelOfflineHandler</c>'s
    /// <c>stream.online</c>/<c>stream.offline</c> triggers — same meaning (the channel now going live),
    /// so one entry per key covers both instead of two colliding literals.</summary>
    private static readonly TemplateHelperContext[] StreamLifecycleAndDiscordContexts =
    [
        TemplateHelperContext.Discord,
        TemplateHelperContext.EventResponse,
        TemplateHelperContext.Pipeline,
    ];

    public static IReadOnlyList<TemplateHelperEntry> All { get; } = BuildEntries();

    /// <summary>The full valid set for one context — the exact contract behind <c>GET /templates/helpers?context=</c>.</summary>
    public static IReadOnlyList<TemplateHelperEntry> ForContext(TemplateHelperContext context) =>
        [.. All.Where(e => e.Contexts.Contains(context))];

    /// <summary>
    /// The valid set for one context, narrowed to what a SPECIFIC EventSub-triggered event actually
    /// seeds (S-OWN16) — e.g. <c>context=eventResponse&amp;eventType=channel.raid</c> excludes
    /// subscription-only helpers like <c>tier</c>/<c>months</c> even though both are valid somewhere in
    /// the EventResponse context. Non-<see cref="TemplateHelperEntry.EventScoped"/> helpers (channel,
    /// time, user identity, etc.) are unaffected — they resolve for every event. <paramref name="eventType"/>
    /// must be a key from <see cref="EventResponsePresetCatalog.EventTypes"/>; an unknown key throws
    /// <see cref="ArgumentException"/> — callers validate against that list before calling (see
    /// <c>TemplatesController</c>).
    /// </summary>
    public static IReadOnlyList<TemplateHelperEntry> ForContext(
        TemplateHelperContext context,
        string eventType
    ) => ForEvent(ForContext(context), eventType);

    /// <summary>
    /// Narrows <paramref name="entries"/> to what one EventSub event seeds: an <see cref="TemplateHelperEntry.EventScoped"/>
    /// entry stays only when the event's preset lists it. An unknown event type throws <see cref="ArgumentException"/>.
    /// </summary>
    public static IReadOnlyList<TemplateHelperEntry> ForEvent(
        IEnumerable<TemplateHelperEntry> entries,
        string eventType
    )
    {
        EventResponsePresetDto preset =
            EventResponsePresetCatalog.Presets.FirstOrDefault(p => p.EventType == eventType)
            ?? throw new ArgumentException($"Unknown event type '{eventType}'.", nameof(eventType));

        return
        [
            .. entries.Where(e =>
                !e.EventScoped
                || preset.Variables.Any(e.Matches)
                || (
                    e.SeedKey is not null
                    && preset.Variables.Contains(e.SeedKey, StringComparer.OrdinalIgnoreCase)
                )
            ),
        ];
    }

    private static TemplateHelperEntry Literal(
        string key,
        TemplateHelperContext[] contexts,
        string descriptionKey,
        bool eventScoped = false
    ) =>
        new(key, contexts, new LocalizedText(descriptionKey), EventScoped: eventScoped)
        {
            Sample = TemplateHelperSamples.For(key),
        };

    private static TemplateHelperEntry Prefixed(
        string displayKey,
        string prefix,
        TemplateHelperContext[] contexts,
        string descriptionKey,
        bool eventScoped = false
    ) =>
        new(displayKey, contexts, new LocalizedText(descriptionKey), prefix, eventScoped)
        {
            Sample = TemplateHelperSamples.For(displayKey),
        };

    /// <summary>One form of the <c>{date:…}</c> expression; every form shares the <c>date:</c> prefix.</summary>
    private static TemplateHelperEntry DateExpression(string displayKey, string descriptionKey) =>
        Prefixed(displayKey, "date:", AllContexts, descriptionKey);

    private static List<TemplateHelperEntry> BuildEntries() =>
        [
            // ── Channel / stream (all contexts) ─────────────────────────────
            Literal("channel", ViewerInfoContexts, "template.helper.channel"),
            Literal("channel.display", ViewerInfoContexts, "template.helper.channel_display"),
            Literal("channel.id", AllContexts, "template.helper.channel_id"),
            Literal("streamer", ViewerInfoContexts, "template.helper.streamer"),
            Literal("stream.title", ViewerInfoContexts, "template.helper.stream_title"),
            Literal("stream.game", ViewerInfoContexts, "template.helper.stream_game"),
            Literal("stream.uptime", ViewerInfoContexts, "template.helper.stream_uptime"),
            Literal("stream.viewers", AllContexts, "template.helper.stream_viewers"),
            Literal("stream.isLive", ViewerInfoContexts, "template.helper.stream_is_live"),
            Literal("stream.startedAt", AllContexts, "template.helper.stream_started_at"),
            Literal("tts.audioconnected", AllContexts, "template.helper.tts_audioconnected"),
            Literal("status", AllContexts, "template.helper.status"),
            Literal("tense", AllContexts, "template.helper.tense"),
            // ── Delivering platform (event response only; the event that fired the template) ──
            Literal("provider", [TemplateHelperContext.EventResponse], "template.helper.provider"),
            // ── Ad breaks (channel.ad_break.begin only) ─────────────────────
            Literal(
                "ad.duration",
                EventSourceOnlyContexts,
                "template.helper.ad_duration",
                eventScoped: true
            ),
            // channel.ad_break.upcoming (the warning before the next ad)
            Literal(
                "ad.when",
                EventSourceOnlyContexts,
                "template.helper.ad_when",
                eventScoped: true
            ),
            Literal(
                "ad.seconds",
                EventSourceOnlyContexts,
                "template.helper.ad_seconds",
                eventScoped: true
            ),
            // channel.clip.created (a new clip made while the channel is live)
            Literal(
                "clip.title",
                EventSourceOnlyContexts,
                "template.helper.clip_title",
                eventScoped: true
            ),
            Literal(
                "clip.creator",
                EventSourceOnlyContexts,
                "template.helper.clip_creator",
                eventScoped: true
            ),
            Literal(
                "clip.url",
                EventSourceOnlyContexts,
                "template.helper.clip_url",
                eventScoped: true
            ),
            Literal(
                "ad.automatic",
                EventSourceOnlyContexts,
                "template.helper.ad_automatic",
                eventScoped: true
            ),
            // Polls (channel.poll.begin and channel.poll.end)
            Literal(
                "poll.title",
                EventSourceAndDiscordContexts,
                "template.helper.poll_title",
                eventScoped: true
            ),
            Literal(
                "poll.status",
                EventSourceOnlyContexts,
                "template.helper.poll_status",
                eventScoped: true
            ),
            Literal(
                "poll.winner",
                EventSourceAndDiscordContexts,
                "template.helper.poll_winner",
                eventScoped: true
            ),
            Literal(
                "poll.winner.votes",
                EventSourceAndDiscordContexts,
                "template.helper.poll_winner_votes",
                eventScoped: true
            ),
            Literal(
                "poll.winner.percentage",
                EventSourceOnlyContexts,
                "template.helper.poll_winner_percentage",
                eventScoped: true
            ),
            Literal(
                "poll.outcome",
                EventSourceOnlyContexts,
                "template.helper.poll_outcome",
                eventScoped: true
            ),
            Literal(
                "poll.results",
                EventSourceAndDiscordContexts,
                "template.helper.poll_results",
                eventScoped: true
            ),
            // Poll start, predictions and hype train (their begin, lock and end events)
            Literal(
                "poll.id",
                EventSourceOnlyContexts,
                "template.helper.poll_id",
                eventScoped: true
            ),
            Literal(
                "poll.duration",
                EventSourceOnlyContexts,
                "template.helper.poll_duration",
                eventScoped: true
            ),
            Literal(
                "poll.choices",
                EventSourceOnlyContexts,
                "template.helper.poll_choices",
                eventScoped: true
            ),
            Literal(
                "prediction.id",
                EventSourceOnlyContexts,
                "template.helper.prediction_id",
                eventScoped: true
            ),
            Literal(
                "prediction.title",
                EventSourceAndDiscordContexts,
                "template.helper.prediction_title",
                eventScoped: true
            ),
            Literal(
                "prediction.window",
                EventSourceOnlyContexts,
                "template.helper.prediction_window",
                eventScoped: true
            ),
            Literal(
                "prediction.outcomes",
                EventSourceOnlyContexts,
                "template.helper.prediction_outcomes",
                eventScoped: true
            ),
            Literal(
                "prediction.total_points",
                EventSourceOnlyContexts,
                "template.helper.prediction_total_points",
                eventScoped: true
            ),
            Literal(
                "prediction.status",
                EventSourceOnlyContexts,
                "template.helper.prediction_status",
                eventScoped: true
            ),
            Literal(
                "prediction.winner",
                EventSourceAndDiscordContexts,
                "template.helper.prediction_winner",
                eventScoped: true
            ),
            Literal(
                "prediction.winner.points",
                EventSourceAndDiscordContexts,
                "template.helper.prediction_winner_points",
                eventScoped: true
            ),
            Literal(
                "prediction.winner.users",
                EventSourceAndDiscordContexts,
                "template.helper.prediction_winner_users",
                eventScoped: true
            ),
            Literal(
                "hype_train.id",
                EventSourceOnlyContexts,
                "template.helper.hype_train_id",
                eventScoped: true
            ),
            Literal(
                "hype_train.level",
                EventSourceOnlyContexts,
                "template.helper.hype_train_level",
                eventScoped: true
            ),
            Literal(
                "hype_train.total",
                EventSourceOnlyContexts,
                "template.helper.hype_train_total",
                eventScoped: true
            ),
            Literal(
                "hype_train.goal",
                EventSourceOnlyContexts,
                "template.helper.hype_train_goal",
                eventScoped: true
            ),
            // ── Follow (channel.follow) ──────────────────────────────────────
            Literal(
                "followed_at",
                EventSourceOnlyContexts,
                "template.helper.followed_at",
                eventScoped: true
            ),
            // ── Subscriptions / gifts / cheers (channel.subscribe, .subscription.message/.gift, .cheer) ──
            Literal(
                "tier",
                EventSourceAndDiscordContexts,
                "template.helper.tier",
                eventScoped: true
            ),
            Literal(
                "months",
                EventSourceAndDiscordContexts,
                "template.helper.months",
                eventScoped: true
            ),
            Literal(
                "streak",
                EventSourceAndDiscordContexts,
                "template.helper.streak",
                eventScoped: true
            ),
            Literal(
                "message",
                EventSourceAndDiscordContexts,
                "template.helper.message",
                eventScoped: true
            ),
            Literal(
                "also_said",
                EventSourceOnlyContexts,
                "template.helper.also_said",
                eventScoped: true
            ),
            Literal(
                "count",
                EventSourceAndDiscordContexts,
                "template.helper.event_count",
                eventScoped: true
            ),
            Literal(
                "anonymous",
                EventSourceOnlyContexts,
                "template.helper.anonymous",
                eventScoped: true
            ),
            Literal(
                "bits",
                EventSourceAndDiscordContexts,
                "template.helper.bits",
                eventScoped: true
            ),
            // A cheer as money: a YouTube Super Chat carries no bits, only this amount.
            Literal(
                "amount",
                EventSourceAndDiscordContexts,
                "template.helper.amount",
                eventScoped: true
            ),
            Literal(
                "currency",
                EventSourceOnlyContexts,
                "template.helper.currency",
                eventScoped: true
            ),
            // ── Gift recipients (channel.subscription.gift.received) ─────────
            Literal("gifter", EventSourceOnlyContexts, "template.helper.gifter", eventScoped: true),
            Literal(
                "gifter.id",
                EventSourceOnlyContexts,
                "template.helper.gifter_id",
                eventScoped: true
            ),
            // ── Raids (channel.raid, channel.raid.out) ──────────────────────
            Literal(
                "viewers",
                EventSourceAndDiscordContexts,
                "template.helper.viewers",
                eventScoped: true
            ),
            // ── Reward redemptions + lifecycle (redemption.add, reward.paused/resumed/enabled/disabled) ──
            Literal("reward", EventSourceOnlyContexts, "template.helper.reward", eventScoped: true),
            Literal(
                "reward.id",
                EventSourceOnlyContexts,
                "template.helper.reward_id",
                eventScoped: true
            ),
            Literal(
                "redemption.id",
                EventSourceOnlyContexts,
                "template.helper.redemption_id",
                eventScoped: true
            ),
            Literal("cost", EventSourceOnlyContexts, "template.helper.cost", eventScoped: true),
            Literal("input", EventSourceOnlyContexts, "template.helper.input", eventScoped: true),
            // ── Moderation (channel.ban, channel.unban) + stream.offline (shares the "duration" key) ──
            Literal(
                "moderator",
                EventSourceOnlyContexts,
                "template.helper.moderator",
                eventScoped: true
            ),
            Literal("reason", EventSourceOnlyContexts, "template.helper.reason", eventScoped: true),
            Literal(
                "duration",
                EventSourceAndDiscordContexts,
                "template.helper.event_duration",
                eventScoped: true
            ),
            // ── Stream lifecycle (stream.online, stream.offline) ─────────────
            Literal(
                "broadcaster",
                StreamLifecycleAndDiscordContexts,
                "template.helper.broadcaster",
                eventScoped: true
            ),
            Literal(
                "title",
                StreamLifecycleAndDiscordContexts,
                "template.helper.title",
                eventScoped: true
            ),
            Literal(
                "game",
                StreamLifecycleAndDiscordContexts,
                "template.helper.game",
                eventScoped: true
            ),
            // ── Engagement triggers (engagement.first_time_chatter/.returning_chatter/.watch_streak/.session_first_message) ──
            Literal(
                "viewer.name",
                EventSourceOnlyContexts,
                "template.helper.viewer_name",
                eventScoped: true
            ),
            // ── Voice trigger (voice.trigger_fired) ──
            Literal(
                "voice.word",
                EventSourceOnlyContexts,
                "template.helper.voice_word",
                eventScoped: true
            ),
            Literal(
                "voice.count",
                EventSourceOnlyContexts,
                "template.helper.voice_count",
                eventScoped: true
            ),
            Literal(
                "voice.sticker",
                EventSourceOnlyContexts,
                "template.helper.voice_sticker",
                eventScoped: true
            ),
            Literal(
                "engagement.daysSinceLastSeen",
                EventSourceOnlyContexts,
                "template.helper.engagement_days_since_last_seen",
                eventScoped: true
            ),
            Literal(
                "engagement.streak",
                EventSourceOnlyContexts,
                "template.helper.engagement_streak",
                eventScoped: true
            ),
            Literal(
                "engagement.months",
                EventSourceOnlyContexts,
                "template.helper.engagement_months",
                eventScoped: true
            ),
            // Seeded beside months rather than left to the operator: the templating language has no
            // arithmetic, so "7 years" could otherwise only be written as a literal that goes stale.
            Literal(
                "engagement.years",
                EventSourceOnlyContexts,
                "template.helper.engagement_years",
                eventScoped: true
            ),
            // ── Supporter events (supporter.tip/.membership/.merch/.charity/.any) ──
            Literal(
                "supporter.name",
                EventSourceOnlyContexts,
                "template.helper.supporter_name",
                eventScoped: true
            ),
            Literal(
                "supporter.kind",
                EventSourceOnlyContexts,
                "template.helper.supporter_kind",
                eventScoped: true
            ),
            Literal(
                "supporter.amount",
                EventSourceOnlyContexts,
                "template.helper.supporter_amount",
                eventScoped: true
            ),
            Literal(
                "supporter.currency",
                EventSourceOnlyContexts,
                "template.helper.supporter_currency",
                eventScoped: true
            ),
            Literal(
                "supporter.tier",
                EventSourceOnlyContexts,
                "template.helper.supporter_tier",
                eventScoped: true
            ),
            Literal(
                "supporter.quantity",
                EventSourceOnlyContexts,
                "template.helper.supporter_quantity",
                eventScoped: true
            ),
            Literal(
                "supporter.message",
                EventSourceOnlyContexts,
                "template.helper.supporter_message",
                eventScoped: true
            ),
            // ── OBS events (obs.<EventType> — obs-control.md §6): flat payload fields are dynamic per
            // event type, so this is a prefix family like custom.<name>.<field> ──
            Prefixed(
                "obs.event.<field>",
                "obs.event.",
                EventSourceOnlyContexts,
                "template.helper.obs_event_field",
                eventScoped: true
            ),
            // ── VTube Studio events (vts.<EventType> — vtube-studio.md §4): same dynamic-field shape ──
            Prefixed(
                "vts.event.<field>",
                "vts.event.",
                EventSourceOnlyContexts,
                "template.helper.vts_event_field",
                eventScoped: true
            ),
            // ── Outbound webhook bodies: the event's own fields, seeded by OutboundWebhookFanoutHandler ──
            Prefixed(
                "event.<field>",
                "event.",
                [TemplateHelperContext.Webhook],
                "template.helper.webhook_event_field"
            ),
            // ── Time / date (all contexts) ──────────────────────────────────
            Literal("time", AllContexts, "template.helper.time"),
            Literal("time.utc", AllContexts, "template.helper.time_utc"),
            Literal("date", AllContexts, "template.helper.date"),
            // ── Date expressions {date:<source>|<step>|…} (all contexts; commands-pipelines.md §
            // "Date and time expressions"). One entry per form, so the helper list shows each one. ──
            DateExpression("date:<source>", "template.helper.date_expr_source"),
            DateExpression("date:<source>|format:<pattern>", "template.helper.date_expr_format"),
            DateExpression("date:<source>|<+/-amount><unit>", "template.helper.date_expr_offset"),
            DateExpression("date:<source>|start:<unit>", "template.helper.date_expr_start"),
            DateExpression("date:<source>|end:<unit>", "template.helper.date_expr_end"),
            DateExpression("date:<source>|next:<weekday>", "template.helper.date_expr_next"),
            DateExpression("date:<source>|prev:<weekday>", "template.helper.date_expr_prev"),
            DateExpression("date:<source>|tz:<zone>", "template.helper.date_expr_tz"),
            DateExpression("date:<source>|lang:<language>", "template.helper.date_expr_lang"),
            DateExpression("date:<source>|relative", "template.helper.date_expr_relative"),
            DateExpression("date:<source>|ordinal", "template.helper.date_expr_ordinal"),
            DateExpression("date:<source>|until[:<unit>]", "template.helper.date_expr_until"),
            DateExpression("date:<source>|since[:<unit>]", "template.helper.date_expr_since"),
            DateExpression("date:<source>|diff:<date>[:<unit>]", "template.helper.date_expr_diff"),
            // ── Bot identity (all contexts) ─────────────────────────────────
            Literal("botname", AllContexts, "template.helper.botname"),
            // ── Random helpers (all contexts) ───────────────────────────────
            Literal("random.user", AllContexts, "template.helper.random_user"),
            Prefixed(
                "random.number.<n>",
                "random.number.",
                AllContexts,
                "template.helper.random_number"
            ),
            Prefixed(
                "random.number.<min>.<max>[.<step>]",
                "random.number.",
                AllContexts,
                "template.helper.random_number_range"
            ),
            Prefixed(
                "roll.<name>.<min>.<max>[.<step>]",
                "roll.",
                AllContexts,
                "template.helper.roll"
            ),
            Prefixed("roll.<name>", "roll.", AllContexts, "template.helper.roll_read"),
            Prefixed(
                "roll.<name>.complement",
                "roll.",
                AllContexts,
                "template.helper.roll_complement"
            ),
            Prefixed(
                "random.pick.<a.b.c>",
                "random.pick.",
                AllContexts,
                "template.helper.random_pick"
            ),
            // ── Named counters / pick-lists / custom-data / transforms (all contexts) ──
            Prefixed("count.<key>", "count.", AllContexts, "template.helper.count"),
            Prefixed("list.pick.<name>", "list.pick.", AllContexts, "template.helper.list_pick"),
            Prefixed(
                "custom.<name>.<field>",
                "custom.",
                AllContexts,
                "template.helper.custom_data"
            ),
            Prefixed(
                "transform.<name>:<text>",
                "transform.",
                AllContexts,
                "template.helper.transform"
            ),
            // ── Command arguments (command only) ────────────────────────────
            Literal("args", CommandArgContexts, "template.helper.args_all"),
            Prefixed("args.<n>", "args.", CommandArgContexts, "template.helper.args"),
            // ── Triggering user (command + event response — no bare trigger user on a timer) ──
            Literal(
                "user",
                [.. ViewerOwnContexts, TemplateHelperContext.Discord],
                "template.helper.user"
            ),
            Literal(
                "user.name",
                [.. ViewerOwnContexts, TemplateHelperContext.Discord],
                "template.helper.user_name"
            ),
            Literal(
                "user.id",
                [.. ViewerOwnContexts, TemplateHelperContext.Discord],
                "template.helper.user_id"
            ),
            Literal(
                "user.provider",
                TriggerContexts,
                "template.helper.user_provider",
                eventScoped: true
            ),
            Literal("user.accountAge", ViewerOwnContexts, "template.helper.user_account_age"),
            Literal("user.followAge", ViewerOwnContexts, "template.helper.user_follow_age"),
            Literal("user.pronouns", ViewerOwnContexts, "template.helper.user_pronouns"),
            Literal("user.messageCount", ViewerOwnContexts, "template.helper.user_message_count"),
            Literal("user.lastmessage", TriggerContexts, "template.helper.user_lastmessage"),
            Literal("user.link", ViewerOwnContexts, "template.helper.user_link"),
            Literal("viewer.messages", TriggerContexts, "template.helper.viewer_messages"),
            Literal("viewer.watchtime", TriggerContexts, "template.helper.viewer_watchtime"),
            Literal("viewer.firstseen", TriggerContexts, "template.helper.viewer_firstseen"),
            Literal("viewer.redemptions", TriggerContexts, "template.helper.viewer_redemptions"),
            Literal("viewer.songrequests", TriggerContexts, "template.helper.viewer_songrequests"),
            Literal("viewer.commands", TriggerContexts, "template.helper.viewer_commands"),
            Literal("viewer.days", TriggerContexts, "template.helper.viewer_days"),
            Literal("viewer.avgperday", TriggerContexts, "template.helper.viewer_avgperday"),
            Literal("viewer.botpercent", TriggerContexts, "template.helper.viewer_botpercent"),
            Prefixed(
                "viewer.data.<key>",
                "viewer.data.",
                TriggerContexts,
                "template.helper.viewer_data"
            ),
            // ── @mention target (command + event response) ─────────────────
            Literal("target", TriggerContexts, "template.helper.target"),
            Literal("target.name", TriggerContexts, "template.helper.target_name"),
            Literal("target.displayname", TriggerContexts, "template.helper.target_displayname"),
            Literal("target.known", TriggerContexts, "template.helper.target_known"),
            Literal("target.id", TriggerContexts, "template.helper.target_id"),
            Literal("target.followAge", TriggerContexts, "template.helper.target_follow_age"),
            Literal("target.lastmessage", TriggerContexts, "template.helper.target_lastmessage"),
            Literal(
                "target.lastmessage.full",
                TriggerContexts,
                "template.helper.target_lastmessage_full"
            ),
            Literal(
                "target.randommessage",
                TriggerContexts,
                "template.helper.target_randommessage"
            ),
            Literal("target.link", TriggerContexts, "template.helper.target_link"),
            Literal("target.messages", TriggerContexts, "template.helper.target_messages"),
            Literal("target.watchtime", TriggerContexts, "template.helper.target_watchtime"),
            Literal("target.firstseen", TriggerContexts, "template.helper.target_firstseen"),
            Literal("target.redemptions", TriggerContexts, "template.helper.target_redemptions"),
            Literal("target.songrequests", TriggerContexts, "template.helper.target_songrequests"),
            Literal("target.commands", TriggerContexts, "template.helper.target_commands"),
            Literal("target.days", TriggerContexts, "template.helper.target_days"),
            Literal("target.avgperday", TriggerContexts, "template.helper.target_avgperday"),
            Literal("target.botpercent", TriggerContexts, "template.helper.target_botpercent"),
            Prefixed(
                "target.data.<key>",
                "target.data.",
                TriggerContexts,
                "template.helper.target_data"
            ),
            // ── Shared subject name + profile link (mirror target when present, else user) ───
            Literal("name", TriggerContexts, "template.helper.name"),
            Literal("link", TriggerContexts, "template.helper.link"),
            // ── Pronoun grammar (bare mirrors target when present, else user) ──
            Literal("subject", TriggerContexts, "template.helper.subject"),
            Literal("object", TriggerContexts, "template.helper.object"),
            Literal("possessive", TriggerContexts, "template.helper.possessive"),
            Literal("presentTense", TriggerContexts, "template.helper.present_tense"),
            Literal("genderedTerm", TriggerContexts, "template.helper.gendered_term"),
            Literal("user.subject", ViewerOwnContexts, "template.helper.user_subject"),
            Literal("user.object", ViewerOwnContexts, "template.helper.user_object"),
            Literal("user.possessive", ViewerOwnContexts, "template.helper.user_possessive"),
            Literal("user.presentTense", ViewerOwnContexts, "template.helper.user_present_tense"),
            Literal("user.genderedTerm", ViewerOwnContexts, "template.helper.user_gendered_term"),
            Literal("user.tense", ViewerOwnContexts, "template.helper.user_tense"),
            Literal("target.subject", TriggerContexts, "template.helper.target_subject"),
            Literal("target.object", TriggerContexts, "template.helper.target_object"),
            Literal("target.possessive", TriggerContexts, "template.helper.target_possessive"),
            Literal("target.presentTense", TriggerContexts, "template.helper.target_present_tense"),
            Literal("target.genderedTerm", TriggerContexts, "template.helper.target_gendered_term"),
            Literal("target.tense", TriggerContexts, "template.helper.target_tense"),
            Prefixed("verb:<sing|plur>", "verb:", TriggerContexts, "template.helper.verb"),
            Prefixed(
                "user.verb:<sing|plur>",
                "user.verb:",
                TriggerContexts,
                "template.helper.user_verb"
            ),
            Prefixed(
                "target.verb:<sing|plur>",
                "target.verb:",
                TriggerContexts,
                "template.helper.target_verb"
            ),
            // ── Discord notification seed aliases (Discord only — S-TWO-TEMPLATE-ENGINES) ──
            // "broadcaster"/"title"/"game" are registered above (StreamLifecycleAndDiscordContexts) —
            // shared verbatim with stream.online/.offline, not duplicated here.
            Literal("channel.name", DiscordOnly, "template.helper.channel_name"),
            Literal("channel.title", DiscordOnly, "template.helper.channel_title"),
            Literal("channel.game", DiscordOnly, "template.helper.channel_game"),
            Literal("channel.platform", DiscordOnly, "template.helper.channel_platform"),
            Literal("channel.url", DiscordOnly, "template.helper.channel_url"),
            Literal("stream.url", DiscordOnly, "template.helper.stream_url"),
            Literal("channel.login", DiscordOnly, "template.helper.channel_login"),
            Literal("channel.avatar", DiscordOnly, "template.helper.channel_avatar"),
            Literal("stream.thumbnail", DiscordOnly, "template.helper.stream_thumbnail"),
            Literal("raw.message", DiscordOnly, "template.helper.raw_message"),
            // ── Playlist-add (!banger) seed aliases — Pipeline only, S-OWN17 ──
            Literal("playlist_id", PlaylistAddOnly, "template.helper.playlist_id"),
            Literal("track_name", PlaylistAddOnly, "template.helper.track_name"),
            // Seeded by song_request_favorite for the steps that follow it. Registered rather than left
            // implicit because save-time validation rejects any placeholder it does not know: an
            // announcement naming the song it just queued would otherwise be unsaveable.
            Literal(
                "music.favorite.track",
                SongRequestFavoriteOnly,
                "template.helper.music_favorite_track"
            ),
            Literal(
                "music.favorite.artist",
                SongRequestFavoriteOnly,
                "template.helper.music_favorite_artist"
            ),
            Literal(
                "music.favorite.count",
                SongRequestFavoriteOnly,
                "template.helper.music_favorite_count"
            ),
            Literal(
                "music.favorite.outcome",
                SongRequestFavoriteOnly,
                "template.helper.music_favorite_outcome"
            ),
            Literal("catalog.item.id", CatalogPurchaseOnly, "template.helper.catalog_item_id"),
            Literal("catalog.item.name", CatalogPurchaseOnly, "template.helper.catalog_item_name"),
            Literal("catalog.item.cost", CatalogPurchaseOnly, "template.helper.catalog_item_cost"),
            Literal(
                "catalog.purchase.id",
                CatalogPurchaseOnly,
                "template.helper.catalog_purchase_id"
            ),
        ];
}
