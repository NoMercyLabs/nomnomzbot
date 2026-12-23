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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Application.Rewards.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Stream;

namespace NomNomzBot.Infrastructure.BackgroundServices;

/// <summary>
/// Manages the bot's per-channel EventSub presence. On startup it subscribes to the per-channel topics for
/// every enabled, onboarded channel; chat is read via EventSub (<c>channel.chat.message</c>) and sent via the
/// Helix chat provider, so there is no IRC join — "active in a channel" is "subscribed to its topics".
/// Channels enabled/disabled at runtime are reconciled on a 5-minute poll: a newly-active channel is subscribed,
/// a no-longer-active channel has its subscriptions torn down.
/// </summary>
public sealed class BotLifecycleService : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<BotLifecycleService> _logger;

    // Channel state tracked locally to detect joins/leaves (keyed by the tenant channel Guid)
    private readonly HashSet<Guid> _joinedChannels = [];
    private readonly Lock _channelLock = new();

    // How many channels reconcile at once. Each channel's topics ride its own broadcaster token (its own
    // Helix rate bucket and WebSocket), so the bound only caps the shared app-token chat-read creates and
    // the database work per wave.
    internal const int MaxConcurrentChannelSyncs = 8;

    // EventSub event types to subscribe to per channel. Internal (not private) so
    // BotLifecycleServiceTopicsTests can assert the desired-subscribe set directly — the InternalsVisibleTo
    // to NomNomzBot.Infrastructure.Tests is already wired for exactly this kind of transport-seam assertion.
    internal static readonly string[] ChannelEventTypes =
    [
        "channel.follow",
        "channel.subscribe",
        "channel.subscription.message",
        "channel.subscription.gift",
        "channel.cheer",
        "channel.raid",
        "channel.raid.outgoing",
        "channel.ban",
        "channel.channel_points_custom_reward_redemption.add",
        "channel.poll.begin",
        "channel.poll.end",
        "channel.prediction.begin",
        "channel.prediction.lock",
        "channel.prediction.end",
        "channel.hype_train.begin",
        "channel.hype_train.end",
        // Charity/Goals ingest (ROADMAP "Small decided items" — ingest-only, no manage endpoints exist
        // because Twitch offers none): scope-gated by channel:read:charity / channel:read:goals (AuthService
        // RequiredScopes) exactly like the channel:read:hype_train-gated hype-train topics above — a missing
        // scope 403s per-topic in TwitchEventSubHostedService.SubscribeAsync (logged + TwitchHelixReauthRequiredEvent)
        // without blocking any other topic's subscribe.
        "channel.charity_campaign.donate",
        "channel.charity_campaign.start",
        "channel.charity_campaign.progress",
        "channel.charity_campaign.stop",
        "channel.goal.begin",
        "channel.goal.progress",
        "channel.goal.end",
        "channel.chat.message",
        "stream.online",
        "stream.offline",
        // The remaining translator-backed surface (twitch-eventsub.md): every subscription type that already
        // has a live IEventSubEventTranslator but was never asked of Twitch. Each is scope-gated exactly like
        // the blocks above — a missing scope 403s that one topic (logged + TwitchHelixReauthRequiredEvent)
        // without blocking any other topic's subscribe.

        // Stream metadata.
        "channel.update",
        // Chat moderation surface (condition carries the bot's user_id — EventSubConditionBuilder.ChatReadEvents).
        "channel.chat.notification",
        "channel.chat.message_delete",
        "channel.chat.clear",
        "channel.chat.clear_user_messages",
        "channel.chat_settings.update",
        "channel.chat.user_message_hold",
        "channel.chat.user_message_update",
        // Progress ticks for the three engagement-tracker topics already subscribed by begin/end.
        "channel.hype_train.progress",
        "channel.poll.progress",
        "channel.prediction.progress",
        // Channel points: redemption lifecycle + reward CRUD + the automatic/custom-power-up redemption paths.
        "channel.channel_points_custom_reward_redemption.update",
        "channel.channel_points_custom_reward.add",
        "channel.channel_points_custom_reward.update",
        "channel.channel_points_custom_reward.remove",
        "channel.channel_points_automatic_reward_redemption.add",
        "channel.custom_power_up_redemption.add",
        // Moderation: unbans, unban requests, moderator/VIP roster changes, and the unified moderate action feed.
        "channel.moderate",
        "channel.unban",
        "channel.unban_request.create",
        "channel.unban_request.resolve",
        "channel.moderator.add",
        "channel.moderator.remove",
        "channel.vip.add",
        "channel.vip.remove",
        // Warnings, suspicious users (ban evasion / low-trust), and Shield Mode.
        "channel.warning.acknowledge",
        "channel.warning.send",
        "channel.suspicious_user.message",
        "channel.suspicious_user.update",
        "channel.shield_mode.begin",
        "channel.shield_mode.end",
        // Shoutouts (sent and received).
        "channel.shoutout.create",
        "channel.shoutout.receive",
        // Ad breaks, the unified Bits event, and the broadcaster-owned user-plane topic. user.update rides
        // the broadcaster's OWN token with their own user_id in the condition, so per-channel is exactly
        // right; user.whisper.message is NOT here — it is the bot identity's inbox, subscribed once as a
        // platform-plane topic (PlatformEventTypes), never per channel (identical bot-id conditions would
        // 409 for every channel after the first).
        "channel.ad_break.begin",
        "channel.bits.use",
        "user.update",
        // Shared Chat session lifecycle.
        "channel.shared_chat.begin",
        "channel.shared_chat.update",
        "channel.shared_chat.end",
        // Subscription lifecycle's missing leg (new/resub/gift were already covered above).
        "channel.subscription.end",
        // AutoMod.
        "automod.message.hold",
        "automod.message.update",
        "automod.settings.update",
        "automod.terms.update",
        // Guest Star (beta — still live per Twitch's EventSub subscription-types reference, not deprecated;
        // scope-gated by channel:read:guest_star / moderator:read:guest_star, same per-topic 403 degradation).
        "channel.guest_star_session.begin",
        "channel.guest_star_session.end",
        "channel.guest_star_guest.update",
        "channel.guest_star_settings.update",
    ];

    // Topics Twitch needs no user authorization for ("No authorization required" in the EventSub reference).
    private static readonly string[] PublicEventTypes =
    [
        "stream.online",
        "stream.offline",
        "channel.update",
        "channel.raid",
        "channel.raid.outgoing",
    ];

    private static readonly EventSubConditionBuilder ModeratorPlane = new();

    // The moderator feeds of a channel whose broadcaster has not signed up: every topic a moderator's own grant
    // can authorize, plus the public ones, so the moderator's dashboard shows what their role allows. No
    // chat-read topic is in it: those carry the bot's own user id and put the bot account in the chat (Stoney,
    // 2026-11-18). (Declared after the fields it reads: static initializers run in textual order.)
    internal static readonly string[] ModeratedChannelEventTypes =
    [
        .. ChannelEventTypes.Where(type =>
            (PublicEventTypes.Contains(type) || ModeratorPlane.IsModeratorPlaneTopic(type))
            && !EventSubConditionBuilder.ChatReadEvents.Contains(type)
        ),
    ];

    // Platform-plane topics — owned by the bot identity itself, subscribed ONCE (tenant Guid.Empty), not per
    // channel. user.whisper.message's condition is the bot's own user_id, identical for every channel, so a
    // per-channel subscribe could only ever have one winner and a 409 for everyone else; inbound whispers carry
    // no channel id and are attributed to the platform sentinel at ingest.
    internal static readonly string[] PlatformEventTypes = ["user.whisper.message"];

    public BotLifecycleService(
        IServiceProvider serviceProvider,
        ILogger<BotLifecycleService> logger
    )
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("BotLifecycleService starting.");

        // During a blue/green overlap the incoming instance is a standby until the outgoing one hands chat
        // ingest over. Subscribing before that would open a second chat session, so the first sync waits for
        // the takeover — and then runs at once instead of up to one 5-minute tick later.
        IActiveInstanceGate? instanceGate = _serviceProvider.GetService<IActiveInstanceGate>();
        if (instanceGate is not null)
            await instanceGate.WaitUntilActiveAsync(stoppingToken);

        // Initial join on startup (or on takeover). Heals topics the previous instance left behind.
        await SyncChannelsAsync(stoppingToken, reconcileStale: true);

        // Periodic sync every 5 minutes to detect dynamic channel changes
        using PeriodicTimer timer = new(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await SyncChannelsAsync(stoppingToken, reconcileStale: false);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "BotLifecycleService: Error syncing channels");
            }
        }
    }

    internal async Task SyncChannelsAsync(CancellationToken ct, bool reconcileStale)
    {
        using IServiceScope scope = _serviceProvider.CreateScope();

        // Every sweep, not only the first: once this instance hands chat ingest over during a deploy, its
        // remaining ticks would re-read moderator rosters and fight the successor over the same topics.
        IActiveInstanceGate? instanceGate = scope.ServiceProvider.GetService<IActiveInstanceGate>();
        if (instanceGate is { IsActiveInstance: false })
            return;

        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ITwitchEventSubService eventSub =
            scope.ServiceProvider.GetRequiredService<ITwitchEventSubService>();

        // FIRST, before the slow per-channel EventSub setup below: a channel that never onboarded is deaf until
        // its moderator's reader is up, and the setup below took over a minute after every deploy.
        // It runs beside that setup, on its own scope, so neither waits for the other.
        Task readersTask = KeepModeratorChatReadersAliveAsync(ct);

        // Get all currently enabled, onboarded, ACTIVE Twitch channels (EventSub is Twitch's own) — a suspended / platform-banned tenant
        // (stream-admin.md §3.2) drops out of the bot's working set on the next reconcile sweep. Live channels
        // come first: after a deploy they are the ones whose viewers notice a deaf bot.
        List<ActiveChannel> activeChannels = await db
            .Channels.Where(c =>
                c.Provider == Domain.Identity.Enums.AuthEnums.Platform.Twitch
                && c.Enabled
                && c.IsOnboarded
                && c.Status == Domain.Identity.Enums.AuthEnums.ChannelStatus.Active
            )
            .OrderByDescending(c => c.IsLive)
            .ThenBy(c => c.Name)
            .Select(c => new ActiveChannel(c.Id, c.Name))
            .ToListAsync(ct);

        HashSet<Guid> activeIds = [.. activeChannels.Select(c => c.Id)];

        HashSet<Guid> toSubscribe;
        HashSet<Guid> toUnsubscribe;

        lock (_channelLock)
        {
            toSubscribe = [.. activeIds.Except(_joinedChannels)];
            toUnsubscribe = [.. _joinedChannels.Except(activeIds)];
        }

        // The bot identity's own platform-plane topics (whisper inbox) — reconciled once per tick, not per
        // channel, and only while the bot actually serves someone. Legacy per-channel whisper rows are retired
        // FIRST: the platform create shares their exact (type + condition) at Twitch, so a lingering winner
        // would 409 the platform subscription forever.
        if (activeChannels.Count > 0)
        {
            try
            {
                await RetireLegacyPerChannelWhisperSubsAsync(db, eventSub, ct);
                await eventSub.EnsureSubscribedAsync(Guid.Empty, PlatformEventTypes, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(
                    ex,
                    "BotLifecycleService: Failed to reconcile platform-plane subscriptions"
                );
            }
        }

        // Reconcile EventSub subscriptions for EVERY active channel each tick (chat is read via
        // channel.chat.message). EnsureSubscribedAsync is idempotent — for an already-joined channel it adopts
        // the live subs and only re-creates ones not yet `enabled`, so a channel stranded by a reconnect
        // self-heals within one tick without waiting for the next reconnect. Channels run side by side: each
        // one's ~74 creates are network-bound and ride that broadcaster's own token, so one at a time left the
        // last channel deaf for minutes after every deploy.
        await Parallel.ForEachAsync(
            activeChannels,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxConcurrentChannelSyncs,
                CancellationToken = ct,
            },
            (channel, token) =>
                new ValueTask(
                    SyncChannelAsync(
                        channel,
                        toSubscribe.Contains(channel.Id),
                        reconcileStale,
                        token
                    )
                )
        );

        await LeaveChatsThatDidNotOnboardAsync(db, eventSub, ct);

        // Channels whose broadcaster has not signed up: the moderator feeds ride a moderator's own grant, so
        // the moderator's dashboard works there (Stoney, 2026-11-06 and 2026-11-18). The bot never joins the chat.
        List<ActiveChannel> moderatedChannels = await db
            .Channels.Where(c =>
                c.Enabled
                && !c.IsOnboarded
                && c.Status == Domain.Identity.Enums.AuthEnums.ChannelStatus.Active
            )
            .OrderByDescending(c => c.IsLive)
            .ThenBy(c => c.Name)
            .Select(c => new ActiveChannel(c.Id, c.Name))
            .ToListAsync(ct);
        await Parallel.ForEachAsync(
            moderatedChannels,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = MaxConcurrentChannelSyncs,
                CancellationToken = ct,
            },
            (channel, token) => new ValueTask(SyncModeratedChannelAsync(channel, token))
        );

        await readersTask;

        // Tear down subscriptions for channels that are no longer active.
        foreach (Guid channelId in toUnsubscribe)
        {
            try
            {
                await eventSub.UnsubscribeAllAsync(channelId, ct);

                lock (_channelLock)
                    _joinedChannels.Remove(channelId);
                _logger.LogInformation(
                    "BotLifecycleService: Unsubscribed channel {ChannelId}",
                    channelId
                );
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(
                    ex,
                    "BotLifecycleService: Failed to unsubscribe channel {ChannelId}",
                    channelId
                );
            }
        }
    }

    // Chat of a channel that never onboarded reaches the bot only through a moderator's own chat reader.
    // Readers used to start when a moderator opened the dashboard and were lost on every restart, so the bot
    // went deaf there whenever nobody was looking (Stoney, 2026-11-06: "I NEED the bot to act on every channel
    // as soon as the message comes in"). Every sweep now asks for the reader of each moderator who holds a
    // role on such a channel; the coordinator's own five-minute throttle keeps repeat asks cheap.
    private async Task KeepModeratorChatReadersAliveAsync(CancellationToken ct)
    {
        try
        {
            using IServiceScope scope = _serviceProvider.CreateScope();
            IModeratorChatReaders? readers =
                scope.ServiceProvider.GetService<IModeratorChatReaders>();
            if (readers is null)
                return;

            IApplicationDbContext db =
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            List<Guid> moderatorIds = await db
                .ChannelMemberships.IgnoreQueryFilters()
                .Where(m =>
                    m.DeletedAt == null
                    && db.Channels.Any(c => c.Id == m.BroadcasterId && !c.IsOnboarded && c.Enabled)
                )
                .Select(m => m.UserId)
                .Distinct()
                .ToListAsync(ct);

            _logger.LogInformation(
                "BotLifecycleService: Keeping chat readers alive for {Count} moderator(s) of channels that never onboarded",
                moderatorIds.Count
            );
            foreach (Guid moderatorId in moderatorIds)
                await readers.RequestSyncAsync(moderatorId);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(ex, "BotLifecycleService: Failed to start moderator chat readers");
        }
    }

    // The bot account holds no chat-read subscription in a channel that did not onboard: those topics carry the
    // bot's own user id and put it in the chat. The moderator's own chat reader feeds the spam watch there
    // (Stoney, 2026-11-18: "Remove yourself from all channels that have not onboarded and ... watch only for
    // spam"). The moderator feeds stay, so the moderator's dashboard keeps working.
    private async Task LeaveChatsThatDidNotOnboardAsync(
        IApplicationDbContext db,
        ITwitchEventSubService eventSub,
        CancellationToken ct
    )
    {
        string[] chatTopics = [.. EventSubConditionBuilder.ChatReadEvents];

        // IgnoreQueryFilters: the sweep has no ambient tenant and must see every channel's rows.
        List<Guid> chatRows = await db
            .EventSubSubscriptions.IgnoreQueryFilters()
            .Where(s =>
                s.DeletedAt == null
                && chatTopics.Contains(s.EventType)
                && db.Channels.Any(c => c.Id == s.BroadcasterId && !c.IsOnboarded)
            )
            .Select(s => s.Id)
            .ToListAsync(ct);

        foreach (Guid rowId in chatRows)
        {
            try
            {
                Result left = await eventSub.UnsubscribeAsync(rowId, ct);
                if (left.IsFailure)
                    _logger.LogWarning(
                        "BotLifecycleService: Could not drop chat subscription {RowId} of a channel that did not onboard: {Error}",
                        rowId,
                        left.ErrorMessage
                    );
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(
                    ex,
                    "BotLifecycleService: Failed to drop chat subscription {RowId}",
                    rowId
                );
            }
        }

        if (chatRows.Count > 0)
            _logger.LogInformation(
                "BotLifecycleService: Left {Count} chat subscription(s) in channels that did not onboard",
                chatRows.Count
            );
    }

    // A channel with no broadcaster token gets the moderator feeds when a team member holds their own live
    // Twitch connection; with none connected there is nothing to authorize and no call is made.
    private async Task SyncModeratedChannelAsync(ActiveChannel channel, CancellationToken ct)
    {
        try
        {
            using IServiceScope scope = _serviceProvider.CreateScope();
            IEventSubActingModeratorSelector? selector =
                scope.ServiceProvider.GetService<IEventSubActingModeratorSelector>();
            if (selector is null || await selector.SelectAsync(channel.Id, ct) is null)
                return;

            ITwitchEventSubService eventSub =
                scope.ServiceProvider.GetRequiredService<ITwitchEventSubService>();
            await eventSub.EnsureSubscribedAsync(channel.Id, ModeratedChannelEventTypes, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "BotLifecycleService: Failed to sync moderated channel {ChannelId}",
                channel.Id
            );
        }
    }

    // Declaratively reconciles one channel's EventSub subscription set, in its own scope — this runs beside
    // the other channels, and a DbContext is not safe to share across concurrent work.
    private async Task SyncChannelAsync(
        ActiveChannel channel,
        bool newlyActive,
        bool reconcileStale,
        CancellationToken ct
    )
    {
        try
        {
            using IServiceScope scope = _serviceProvider.CreateScope();
            ITwitchEventSubService eventSub =
                scope.ServiceProvider.GetRequiredService<ITwitchEventSubService>();

            Result subscribed = await eventSub.EnsureSubscribedAsync(
                channel.Id,
                ChannelEventTypes,
                ct
            );

            // After a restart or handover the previous process's subscriptions linger at Twitch on its
            // dead session (~1 min), so our creates 409 and park as "pending" until the next 5-minute tick —
            // minutes of a deaf bot. Reconcile deletes those stale-session topics and re-creates ours now.
            if (reconcileStale && subscribed.IsFailure)
                await eventSub.ReconcileAsync(channel.Id, ct);

            // A moderator.add/remove missed while no session was open would leave the bot's moderator status
            // wrong forever; re-reading it every sweep heals that within one tick.
            await ReconcileBotModeratorStatusAsync(
                scope.ServiceProvider.GetRequiredService<IBotModeratorStatusService>(),
                channel,
                ct
            );

            if (!newlyActive)
                return;

            lock (_channelLock)
                _joinedChannels.Add(channel.Id);
            _logger.LogInformation(
                "BotLifecycleService: Subscribed channel #{ChannelName} ({Id})",
                channel.Name,
                channel.Id
            );

            // Bootstrap live status from Helix — stream.online won't fire for a stream that is
            // already live when we first subscribe, so we must poll once to set the initial state.
            await BootstrapLiveStatusAsync(
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
                scope.ServiceProvider.GetRequiredService<ITwitchStreamsApi>(),
                scope.ServiceProvider.GetRequiredService<IOfflineRewardService>(),
                channel.Id,
                ct
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "BotLifecycleService: Failed to subscribe channel #{ChannelName}",
                channel.Name
            );
        }
    }

    // An unreadable roster (no moderation:read grant, Twitch down) is inconclusive and leaves the status as it
    // was; the missing grant itself is surfaced by the grant-gap inbox source, so this only logs at debug.
    private async Task ReconcileBotModeratorStatusAsync(
        IBotModeratorStatusService botModeratorStatus,
        ActiveChannel channel,
        CancellationToken ct
    )
    {
        Result reconciled = await botModeratorStatus.ReconcileAsync(channel.Id, ct);
        if (reconciled.IsFailure)
            _logger.LogDebug(
                "BotLifecycleService: bot moderator status of #{ChannelName} not re-read: {Error} ({Code})",
                channel.Name,
                reconciled.ErrorMessage,
                reconciled.ErrorCode
            );
    }

    // One-shot data repair that stays idempotent: user.whisper.message used to be in the per-channel
    // catalogue, leaving one enabled winner row plus perpetually-409-pending rows for every other channel.
    // Retire them all (delete at Twitch + revoke the registry row) so the single platform-plane subscription
    // can claim the (type + condition) key. Finds nothing on every tick after the first.
    private async Task RetireLegacyPerChannelWhisperSubsAsync(
        IApplicationDbContext db,
        ITwitchEventSubService eventSub,
        CancellationToken ct
    )
    {
        List<Guid> legacyIds = await db
            .EventSubSubscriptions.Where(s =>
                s.EventType == "user.whisper.message" && s.BroadcasterId != Guid.Empty
            )
            .Select(s => s.Id)
            .ToListAsync(ct);

        foreach (Guid subscriptionId in legacyIds)
        {
            Result retired = await eventSub.UnsubscribeAsync(subscriptionId, ct);
            if (retired.IsFailure)
                _logger.LogWarning(
                    "BotLifecycleService: Failed to retire legacy per-channel whisper subscription {SubscriptionId}: {Error}",
                    subscriptionId,
                    retired.ErrorMessage
                );
        }

        if (legacyIds.Count > 0)
            _logger.LogInformation(
                "BotLifecycleService: Retired {Count} legacy per-channel whisper subscription(s) in favor of the platform-plane one",
                legacyIds.Count
            );
    }

    // Poll Helix once to get the channel's current stream state when we first subscribe. EventSub only
    // delivers stream.online for transitions — not for streams that are already live when we subscribe —
    // so the initial IsLive / title / game would otherwise stay stale until the streamer goes offline
    // and back online.
    private async Task BootstrapLiveStatusAsync(
        IApplicationDbContext db,
        ITwitchStreamsApi streams,
        IOfflineRewardService offlineRewards,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        try
        {
            Channel? channel = await db.Channels.FindAsync([broadcasterId], ct);
            if (channel is null)
                return;

            Result<TwitchStream> result = await streams.GetStreamAsync(broadcasterId, ct);

            // Same tri-state rule as the poll (StreamStatusPollingService.ApplyStreamState): only an empty-data
            // NotFound is a real "offline". Any other failure (rate-limit / 401 / 5xx / transport) is an
            // inconclusive read — leave the last-known IsLive rather than flip a live channel offline at startup.
            if (result.IsFailure && result.ErrorCode != TwitchErrorCodes.NotFound)
                return;

            bool wasLive = channel.IsLive;
            channel.IsLive = result.IsSuccess;
            if (result.IsSuccess)
            {
                if (!string.IsNullOrEmpty(result.Value.Title))
                    channel.Title = result.Value.Title;
                if (!string.IsNullOrEmpty(result.Value.GameName))
                    channel.GameName = result.Value.GameName;
            }

            // A stream row left open by a restart or a missed stream.offline is closed on this offline read.
            bool closedRows =
                result.IsFailure
                && await StreamRowReconciler.CloseOpenStreamsAsync(
                    db,
                    channel,
                    TimeProvider.System.GetUtcNow(),
                    ct
                );

            if (channel.IsLive != wasLive || result.IsSuccess || closedRows)
                await db.SaveChangesAsync(ct);

            // No stream edge fires for a state the bot started into, so this confirmed read applies the
            // offline switch for rewards itself.
            await offlineRewards.ApplyLiveStateAsync(broadcasterId, channel.IsLive, ct);

            _logger.LogInformation(
                "BotLifecycleService: Bootstrapped live status for channel {BroadcasterId}: IsLive={IsLive}",
                broadcasterId,
                channel.IsLive
            );
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "BotLifecycleService: Could not bootstrap live status for channel {BroadcasterId}",
                broadcasterId
            );
        }
    }

    private sealed record ActiveChannel(Guid Id, string Name);
}
