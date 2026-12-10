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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;

namespace NomNomzBot.Infrastructure.Stream.Jobs;

/// <summary>
/// Reconciles every registered channel's live status from Helix Get Streams on a fixed cadence, so the dashboard
/// shows LIVE / offline correctly even when the EventSub <c>stream.online</c> transition never arrives. On the
/// WebSocket transport <c>stream.online</c> is a cost-1 public topic that Twitch drops once the per-token cost cap
/// is hit (twitch-eventsub.md §3.3 / the deferred conduit item), so a channel that goes live AFTER the bot
/// subscribed would otherwise stay "offline" in the registry until the process restarts — the reported bug
/// (a live channel showing offline on the dashboard). This poll is the backstop: it keeps
/// <see cref="ChannelContext.IsLive"/> + <see cref="Channel.IsLive"/> (and title / game) fresh from the
/// authoritative Helix read.
/// <para>
/// It also closes a <c>Stream</c> row it never created (the online→offline creation/finalization stays
/// <see cref="NomNomzBot.Infrastructure.Stream.EventHandlers.ChannelOnlineHandler"/>/<c>ChannelOfflineHandler</c>'s
/// job) when it detects a live→offline edge on a channel whose <c>Stream.EndedAt</c> is still null — the backstop
/// for a dropped/missed <c>stream.offline</c> EventSub notification. Without this, that row's <c>EndedAt</c> stays
/// null forever, so <c>ILiveWindowResolver</c> treats every future instant as still "inside" that one stream and
/// the next viewer activity — even days later — folds the entire gap into <c>WatchSession</c>/
/// <c>ViewerProfile.TotalWatchSeconds</c> as watch time. This was the root cause of every viewer showing
/// thousands of minutes of watch time far beyond real elapsed streaming time (found 2026-08-27).
/// </para>
/// <para>
/// It is a status RECONCILER only — it never creates <c>Stream</c> records or runs <c>stream_online</c>
/// event-response pipelines (those stay the EventSub path's job in <c>ChannelOnlineHandler</c>), so a poll-detected
/// transition can never double-fire a "we're live!" announcement. Helix Get Streams runs on the platform bot (app)
/// token, so the poll stays dormant until onboarding completes — gated on <see cref="IPlatformBotReadinessGate"/>,
/// re-checked each tick so it activates without a restart. Auto-discovered by <c>AddHostedWorkers</c>.
/// </para>
/// </summary>
public sealed class StreamStatusPollingService : BackgroundService
{
    // Fresh enough for a "live now" indicator without hammering Helix; Get Streams is a cheap app-token read and
    // the cost cap that motivates this poll only bites the EventSub public topics, never this REST call.
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(2);

    private readonly IChannelRegistry _channels;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<StreamStatusPollingService> _logger;

    // Latches the "waiting for onboarding" log so the dormant path logs once, not on every tick.
    private int _waitingLogged;

    public StreamStatusPollingService(
        IChannelRegistry channels,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<StreamStatusPollingService> logger
    )
    {
        _channels = channels;
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // A blue/green standby primes on takeover, not at boot: until then the live colour polls.
            await WaitUntilActiveAsync(stoppingToken);

            // Self-priming: reconcile immediately on startup (covers streams already live before we subscribed),
            // then on every interval tick until the host stops.
            await PollAllAsync(stoppingToken);

            using PeriodicTimer timer = new(PollInterval);
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await PollAllAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Host is shutting down — end the loop quietly.
        }
    }

    private async Task WaitUntilActiveAsync(CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();
        IActiveInstanceGate? instanceGate = scope.ServiceProvider.GetService<IActiveInstanceGate>();
        if (instanceGate is not null)
            await instanceGate.WaitUntilActiveAsync(ct);
    }

    // Internal (not private) so tests can drive a single deterministic tick —
    // InternalsVisibleTo(NomNomzBot.Infrastructure.Tests) is already wired for exactly this seam.
    internal async Task PollAllAsync(CancellationToken ct)
    {
        IReadOnlyCollection<ChannelContext> channels = _channels.GetAll();
        if (channels.Count == 0)
            return;

        try
        {
            using IServiceScope scope = _scopeFactory.CreateScope();

            // Blue/green overlap: only the ACTIVE instance polls. Each colour sees the offline→live edge
            // in its own memory, so two pollers journal every stream start and end twice.
            IActiveInstanceGate? instanceGate =
                scope.ServiceProvider.GetService<IActiveInstanceGate>();
            if (instanceGate is { IsActiveInstance: false })
                return;

            IPlatformBotReadinessGate gate =
                scope.ServiceProvider.GetRequiredService<IPlatformBotReadinessGate>();
            if (!await gate.IsPlatformBotConfiguredAsync(ct))
            {
                if (Interlocked.Exchange(ref _waitingLogged, 1) == 0)
                    _logger.LogInformation(
                        "Stream status poll: waiting for onboarding before polling Helix."
                    );
                return;
            }
            Interlocked.Exchange(ref _waitingLogged, 0);

            ITwitchStreamsApi streams =
                scope.ServiceProvider.GetRequiredService<ITwitchStreamsApi>();
            IApplicationDbContext db =
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            IEventBus eventBus = scope.ServiceProvider.GetRequiredService<IEventBus>();

            int changed = 0;
            foreach (ChannelContext ctx in channels)
            {
                try
                {
                    Channel? dbChannel = await db.Channels.FindAsync([ctx.BroadcasterId], ct);
                    if (dbChannel is null)
                        continue;

                    // Kick's live/offline transition is already the webhook's job (livestream.status.updated
                    // now publishes the canonical ChannelOnlineEvent/ChannelOfflineEvent — S027); this poll's
                    // Helix Get Streams call means nothing for a Kick tenant. It still owns the one thing Kick's
                    // webhook payload never carries: a fresh concurrent viewer count.
                    if (dbChannel.Provider == AuthEnums.Platform.Kick)
                    {
                        await PollKickViewerCountAsync(scope.ServiceProvider, ctx, ct);
                        continue;
                    }

                    // A YouTube tenant has no Twitch id: Helix answers "not found", which this poll would
                    // read as offline mid-stream. Its live state belongs to YouTubeLiveChatPollWorker.
                    if (dbChannel.Provider == AuthEnums.Platform.YouTube)
                        continue;

                    bool wasLive = ctx.IsLive;
                    string? openStreamId = ctx.CurrentStreamId;

                    Result<TwitchStream> result = await streams.GetStreamAsync(
                        ctx.BroadcasterId,
                        ct
                    );
                    if (ApplyStreamState(ctx, dbChannel, result))
                        changed++;

                    // Backstop for a dropped/missed stream.offline EventSub notification: the poll just
                    // detected the live→offline edge itself, but the Stream row ChannelOnlineHandler opened
                    // is only ever closed by ChannelOfflineHandler — which never ran. Close it here so it
                    // doesn't stay open forever (see the class doc for the watch-time inflation this caused).
                    if (wasLive && !ctx.IsLive && openStreamId is not null)
                    {
                        Domain.Stream.Entities.Stream? openStream = await db.Streams.FindAsync(
                            [openStreamId],
                            ct
                        );
                        if (openStream is not null && openStream.EndedAt is null)
                        {
                            openStream.EndedAt = _timeProvider.GetUtcNow();
                            changed++;
                        }
                        ctx.CurrentStreamId = null;
                    }

                    // A restart or a missed stream.offline leaves a row open with no in-memory edge to see.
                    // Any conclusive "offline" read closes every open row of the channel.
                    if (
                        result is { IsFailure: true, ErrorCode: TwitchErrorCodes.NotFound }
                        && await StreamRowReconciler.CloseOpenStreamsAsync(
                            db,
                            dbChannel,
                            _timeProvider.GetUtcNow(),
                            ct
                        )
                    )
                        changed++;

                    // Each live poll doubles as a viewer-count sample: journaled, it becomes the
                    // per-stream viewer time series the daily PeakViewers aggregate folds from.
                    StreamViewerCountSampledEvent? sample = BuildViewerCountSample(
                        ctx.BroadcasterId,
                        result
                    );
                    if (sample is not null)
                        await eventBus.PublishAsync(sample, ct);

                    // Fold the same sample into THIS stream's peak (the per-stream analytics read it) —
                    // written only when the count actually exceeds the stored peak.
                    if (result.IsSuccess && ctx.CurrentStreamId is { } currentStreamId)
                    {
                        Domain.Stream.Entities.Stream? streamRow = await db.Streams.FindAsync(
                            [currentStreamId],
                            ct
                        );
                        if (FoldPeakViewers(streamRow, result.Value.ViewerCount))
                            changed++;
                        if (
                            streamRow is not null
                            && StreamRowReconciler.BackfillMetadata(streamRow, dbChannel)
                        )
                            changed++;
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogWarning(
                        ex,
                        "Stream status poll failed for channel {BroadcasterId}; retrying next tick.",
                        ctx.BroadcasterId
                    );
                }
            }

            if (changed > 0)
            {
                await db.SaveChangesAsync(ct);
                _logger.LogDebug("Stream status poll reconciled {Count} channel(s).", changed);
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogError(
                ex,
                "Stream status poll iteration failed; retrying at the next interval."
            );
        }
    }

    /// <summary>
    /// Kick's viewer-count backstop: reads the current channel (<c>GET /public/v1/channels</c>) on the
    /// streamer's own vaulted token and refreshes only <see cref="ChannelContext.ViewerCount"/> — live/
    /// offline state and title/category stay the webhook's job (<c>KickWebhookIngest</c>), so a stale or
    /// failed read here can never fight the canonical online/offline event the webhook already published.
    /// A missing token or a failed read is a silent no-op (0 once offline, unchanged otherwise) — the same
    /// honest-degradation posture <see cref="KickChatPlatform"/> uses for a tenant with no usable token.
    /// </summary>
    private static async Task PollKickViewerCountAsync(
        IServiceProvider services,
        ChannelContext ctx,
        CancellationToken ct
    )
    {
        Application.Contracts.Kick.IKickAccessTokenProvider tokens =
            services.GetRequiredService<Application.Contracts.Kick.IKickAccessTokenProvider>();
        Application.Contracts.Kick.IKickApiClient client =
            services.GetRequiredService<Application.Contracts.Kick.IKickApiClient>();

        Application.Contracts.Kick.KickAccess? access = await tokens.GetAsync(
            ctx.BroadcasterId,
            ct
        );
        if (access is null)
            return;

        Result<Application.Contracts.Kick.KickChannel> read = await client.GetChannelAsync(
            access.AccessToken,
            access.BroadcasterUserId,
            ct
        );
        if (read.IsSuccess)
            ctx.ViewerCount = read.Value.IsLive ? read.Value.ViewerCount : 0;
    }

    /// <summary>
    /// A journalable viewer-count sample for a LIVE Get Streams read — null while offline (no samples,
    /// no journal noise) or when the payload carries no stream id to attribute the sample to.
    /// </summary>
    internal static StreamViewerCountSampledEvent? BuildViewerCountSample(
        Guid broadcasterId,
        Result<TwitchStream> result
    ) =>
        (result.IsSuccess && !string.IsNullOrEmpty(result.Value.Id)) switch
        {
            true => new StreamViewerCountSampledEvent
            {
                BroadcasterId = broadcasterId,
                ViewerCount = result.Value.ViewerCount,
                StreamId = result.Value.Id,
            },
            false => null,
        };

    /// <summary>
    /// Folds a live viewer-count sample into the stream row's <c>PeakViewers</c>: true (and stamps) only
    /// when the sample exceeds the stored peak, so the once-per-poll write happens just on new highs.
    /// </summary>
    internal static bool FoldPeakViewers(Domain.Stream.Entities.Stream? streamRow, int viewerCount)
    {
        if (streamRow is null || viewerCount <= (streamRow.PeakViewers ?? -1))
            return false;
        streamRow.PeakViewers = viewerCount;
        return true;
    }

    /// <summary>
    /// Reconciles one channel's live state from a Helix Get Streams result into both the in-memory
    /// <paramref name="ctx"/> (what the dashboard reads) and the persisted <paramref name="dbChannel"/>. Returns
    /// true when a persisted field (IsLive / Title / GameName) changed, so the caller saves once per cycle.
    /// <para>
    /// A Get Streams read has THREE outcomes, and only two are conclusive: success ⇒ LIVE (the stream was in
    /// <c>data[]</c>); a <see cref="TwitchErrorCodes.NotFound"/> failure ⇒ genuinely OFFLINE (Twitch returned an
    /// empty <c>data[]</c>); any OTHER failure (rate-limit / 401 / 5xx / transport / malformed JSON) is
    /// INCONCLUSIVE — the read broke, so IsLive is left exactly as EventSub last set it and NOTHING is written.
    /// Treating every <c>IsFailure</c> as "offline" (the old behaviour) is the recurring "a live channel shows
    /// offline" bug: this poll runs every ~2 minutes, so a single transient Helix hiccup flipped a live channel
    /// offline and it stuck until the next successful poll.
    /// </para>
    /// </summary>
    internal static bool ApplyStreamState(
        ChannelContext ctx,
        Channel dbChannel,
        Result<TwitchStream> result
    )
    {
        // Inconclusive read (a failure that is NOT the empty-data NotFound) — never downgrade a live channel on a
        // broken call. Leave live state untouched; EventSub stream.online/offline remains the source of truth.
        if (result.IsFailure && result.ErrorCode != TwitchErrorCodes.NotFound)
            return false;

        bool wasLive = ctx.IsLive;
        bool isLive = result.IsSuccess;
        bool changed = dbChannel.IsLive != isLive;

        ctx.IsLive = isLive;
        dbChannel.IsLive = isLive;

        // Concurrent viewer count is transient live state — kept only in the in-memory ctx the dashboard reads, not
        // persisted (the Channel row has no viewer-count column, and a per-poll DB write of a constantly-moving value
        // would be needless churn). The dashboard reads ctx.ViewerCount, so setting it here is what makes the count
        // show at startup and stay fresh without a per-request Helix call. 0 once offline.
        ctx.ViewerCount = isLive ? result.Value.ViewerCount : 0;

        if (isLive)
        {
            TwitchStream stream = result.Value;
            // Always fill the context (a restart leaves it empty while the row already matches);
            // write the row only when its value differs.
            if (!string.IsNullOrEmpty(stream.Title))
            {
                ctx.CurrentTitle = stream.Title;
                if (dbChannel.Title != stream.Title)
                {
                    dbChannel.Title = stream.Title;
                    changed = true;
                }
            }
            if (!string.IsNullOrEmpty(stream.GameName))
            {
                ctx.CurrentGame = stream.GameName;
                if (dbChannel.GameName != stream.GameName)
                {
                    dbChannel.GameName = stream.GameName;
                    changed = true;
                }
            }
            // Rising edge (offline → live): anchor the uptime clock the dashboard reads.
            if (!wasLive)
            {
                ctx.WentLiveAt = stream.StartedAt;
                ctx.LastStreamStartedAt = null;
            }
        }
        else if (wasLive)
        {
            // Falling edge (live → offline): the uptime anchor is no longer meaningful, but a late
            // EventSub offline still needs the go-live moment to measure the stream.
            if (ctx.WentLiveAt is not null)
                ctx.LastStreamStartedAt = ctx.WentLiveAt;
            ctx.WentLiveAt = null;
        }

        return changed;
    }
}
