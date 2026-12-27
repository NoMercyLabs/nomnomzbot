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

using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Chat;
using NomNomzBot.Application.Contracts.YouTube;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Chat.Events;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Stream.Events;
using NomNomzBot.Infrastructure.Platform.Eventing;
using NomNomzBot.Infrastructure.Stream;

namespace NomNomzBot.Infrastructure.Chat.YouTube;

/// <summary>
/// The YouTube chat READ ingest (combined-chat item 6) — polls each YouTube-connected streamer's live
/// chat(s) and publishes every message as the canonical <see cref="ChatMessageReceivedEvent"/>
/// (<c>Provider = youtube</c>), so persistence, the dashboard hub push, and the analytics projections all
/// fire through the ONE substrate Twitch chat already uses.
///
/// Cadence is quota-aware (the Data API bills every call): while a channel is offline only a cheap
/// liveness probe runs every 2 minutes; while live, message pages follow the API-directed
/// <c>pollingIntervalMillis</c> with a 5-second floor. On going live the streamer's YouTube presence is
/// provisioned as its own tenant <c>Channel</c> row (<see cref="IPlatformChannelProvisioner"/>) keyed by
/// their YouTube channel id, and the FIRST page of EACH broadcast (which returns recent history, not new
/// messages) only bootstraps that broadcast's paging cursor — everything after it flows live. A worker
/// restart mid-stream re-reads that history page the same way, so the feed never floods with duplicates.
///
/// A channel CAN run more than one concurrent active broadcast (e.g. simultaneous multi-encoder streams);
/// every active broadcast returned by <see cref="IYouTubeLiveChatClient.GetActiveLiveChatsAsync"/> is
/// tracked and paged independently under the SAME tenant, never just the first. The send path
/// (<see cref="IYouTubeLiveChatSessionRegistry"/>) still designates one PRIMARY chat for outbound writes —
/// YouTube has no concept of "the" chat to reply into across broadcasts, so the first resolved broadcast
/// is used, matching the single-broadcast behavior for the overwhelming common case.
///
/// The streamer's own channel identity (<see cref="IYouTubeLiveChatClient.GetOwnChannelAsync"/>) does not
/// change during a connection's lifetime, so it is resolved once and cached (12h) rather than re-fetched on
/// every liveness transition — a channel that goes live/offline/live several times in a session must not
/// re-burn quota on an identity read that can never have changed.
///
/// The worker is also YouTube's live tracker: every live/offline transition stamps the tenant
/// <c>Channel.IsLive</c> row the dashboard's <c>platformsLive</c> aggregates, and the first
/// confirmed-offline probe after a (re)start sweeps a stale flag a mid-stream crash left behind. It is
/// also the concurrent-viewer sampler for YouTube: while live, every ~2 minutes it re-reads
/// <c>liveStreamingDetails.concurrentViewers</c> for each tracked broadcast and journals a
/// <see cref="StreamViewerCountSampledEvent"/> — the same per-stream viewer time series Twitch/Kick already
/// produce, so YouTube's peak-viewers analytics and any future dashboard viewer-count display are fed too.
/// </summary>
public sealed class YouTubeLiveChatPollWorker : BackgroundService
{
    private static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LivenessInterval = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan MissingScopeBackoff = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan TransientFailureBackoff = TimeSpan.FromMinutes(1);

    // A used-up quota stays used up until Google resets it at midnight Pacific time; retrying every minute
    // only burns more of tomorrow's budget, so it waits longer than a plain server error.
    private static readonly TimeSpan QuotaBackoff = TimeSpan.FromMinutes(5);
    private const string QuotaExceeded = "QUOTA_EXCEEDED";
    private static readonly TimeSpan LivePollFloor = TimeSpan.FromSeconds(5);

    // The own-channel identity cannot change mid-connection; 12h comfortably outlives any single stream
    // session while still eventually refreshing across long-running processes.
    private static readonly TimeSpan OwnChannelCacheDuration = TimeSpan.FromHours(12);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IYouTubeLiveChatClient _client;
    private readonly IYouTubeLiveChatSessionRegistry _sessions;
    private readonly IMemoryCache _cache;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<YouTubeLiveChatPollWorker> _logger;

    // Per-broadcaster poll state, touched only from the single tick loop (and single-threaded tests).
    private readonly Dictionary<Guid, PollState> _states = [];

    public YouTubeLiveChatPollWorker(
        IServiceScopeFactory scopeFactory,
        IYouTubeLiveChatClient client,
        IYouTubeLiveChatSessionRegistry sessions,
        IMemoryCache cache,
        TimeProvider timeProvider,
        ILogger<YouTubeLiveChatPollWorker> logger
    )
    {
        _scopeFactory = scopeFactory;
        _client = client;
        _sessions = sessions;
        _cache = cache;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("YouTubeLiveChatPollWorker started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                try
                {
                    await TickAsync(stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    // The delay MUST still run on a throwing tick — otherwise a persistent failure (DB down,
                    // etc.) spins the loop hot with zero backoff, hammering whatever just failed.
                    _logger.LogError(ex, "YouTubeLiveChatPollWorker tick failed");
                }

                await Task.Delay(TickInterval, _timeProvider, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    // Internal (not private) so tests can drive a single deterministic tick —
    // InternalsVisibleTo(NomNomzBot.Infrastructure.Tests) is already wired for exactly this seam.
    internal async Task TickAsync(CancellationToken ct)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();

        // Blue/green overlap: only the ACTIVE instance reads YouTube chat. Two colours polling the same
        // chat publish every message twice (double command answers) and spend the Data API quota twice.
        IActiveInstanceGate? instanceGate = scope.ServiceProvider.GetService<IActiveInstanceGate>();
        if (instanceGate is { IsActiveInstance: false })
            return;

        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        // Every channel with a connected YouTube vault entry is a poll candidate (S036c-b); a disconnect
        // drops its state so a stale live session never keeps polling a revoked token.
        List<Guid> connected = await db
            .IntegrationConnections.Where(c =>
                c.Provider == AuthEnums.IntegrationProvider.YouTube
                && c.Status == AuthEnums.IntegrationStatus.Connected
                && c.BroadcasterId != null
            )
            .Select(c => c.BroadcasterId!.Value)
            .Distinct()
            .ToListAsync(ct);

        // A channel the bot left is dropped like a disconnected one. A query of its own: it ignores the query
        // filters, and that would reach the connections above too.
        List<Guid> left = await ChannelOpenness
            .LeftChannels(db)
            .Where(c => connected.Contains(c.Id))
            .Select(c => c.Id)
            .ToListAsync(ct);
        connected.RemoveAll(left.Contains);

        foreach (Guid gone in _states.Keys.Where(id => !connected.Contains(id)).ToList())
        {
            if (_states.Remove(gone, out PollState? removed) && removed.IsLive)
            {
                _sessions.SetOffline(removed.TenantId);
                // A disconnect ends our tracking — a tenant we can no longer observe must not keep
                // claiming to be live on the dashboard.
                await SetTenantLiveAsync(db, removed.TenantId, live: false, ct);
            }
        }

        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;
        foreach (Guid broadcasterId in connected)
        {
            if (!_states.TryGetValue(broadcasterId, out PollState? state))
            {
                state = new();
                _states[broadcasterId] = state;
            }

            if (now < state.NextDueUtc)
                continue;

            try
            {
                await PollChannelAsync(scope.ServiceProvider, broadcasterId, state, ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(
                    ex,
                    "YouTube chat poll failed for broadcaster {BroadcasterId}",
                    broadcasterId
                );
                state.NextDueUtc = now + TransientFailureBackoff;
            }
        }
    }

    private async Task PollChannelAsync(
        IServiceProvider services,
        Guid broadcasterId,
        PollState state,
        CancellationToken ct
    )
    {
        DateTime now = _timeProvider.GetUtcNow().UtcDateTime;

        IYouTubeAccessTokenProvider tokens =
            services.GetRequiredService<IYouTubeAccessTokenProvider>();
        string? accessToken = await tokens.GetAccessTokenAsync(broadcasterId, ct);
        if (accessToken is null)
        {
            // No usable token (vault miss / failed refresh) — the integration status flow owns re-auth.
            await GoOfflineAsync(services, state, now + MissingScopeBackoff, ct);
            return;
        }

        if (!state.IsLive)
        {
            await ProbeLivenessAsync(services, broadcasterId, state, accessToken, now, ct);
            return;
        }

        await ReadPagesAsync(services, broadcasterId, state, accessToken, now, ct);
    }

    private async Task ProbeLivenessAsync(
        IServiceProvider services,
        Guid broadcasterId,
        PollState state,
        string accessToken,
        DateTime now,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<YouTubeActiveChat>> active = await _client.GetActiveLiveChatsAsync(
            accessToken,
            ct
        );
        if (active.IsFailure)
        {
            state.NextDueUtc =
                now
                + active.ErrorCode switch
                {
                    "MISSING_SCOPE" => MissingScopeBackoff,
                    QuotaExceeded => QuotaBackoff,
                    _ => TransientFailureBackoff,
                };
            if (active.ErrorCode == "MISSING_SCOPE")
                _logger.LogWarning(
                    "YouTube liveness probe for {BroadcasterId} lacks the required scope — re-grant needed",
                    broadcasterId
                );
            if (active.ErrorCode == QuotaExceeded)
                await NoteQuotaExhaustedAsync(services, broadcasterId, state, ct);
            return;
        }

        await NoteQuotaRestoredAsync(services, broadcasterId, state, ct);

        if (active.Value.Count == 0)
        {
            // First confirmed-offline probe after a (re)start: a tenant row left IsLive=true by a crash
            // mid-stream would otherwise claim live forever — resolve the own-channel id ONCE and clear it.
            if (!state.StaleLiveChecked)
            {
                Result<YouTubeOwnChannel> identity = await ResolveOwnChannelCachedAsync(
                    broadcasterId,
                    accessToken,
                    ct
                );
                if (identity.IsSuccess)
                {
                    state.StaleLiveChecked = true;
                    IApplicationDbContext sweepDb =
                        services.GetRequiredService<IApplicationDbContext>();
                    Guid staleTenantId = await sweepDb
                        .Channels.Where(c =>
                            c.Provider == AuthEnums.Platform.YouTube
                            && c.ExternalChannelId == identity.Value.ChannelId
                        )
                        .Select(c => c.Id)
                        .FirstOrDefaultAsync(ct);
                    Channel? stale = (staleTenantId == Guid.Empty) switch
                    {
                        true => null,
                        false => await SetTenantLiveAsync(sweepDb, staleTenantId, live: false, ct),
                    };
                    if (stale is not null)
                        await PublishOfflineAsync(services, stale, ct);
                }
            }

            state.NextDueUtc = now + LivenessInterval;
            return;
        }

        // Going live: pin the streamer's own YouTube channel identity (cached — it cannot change mid
        // connection) and provision its tenant row — the stable Guid every persisted message and hub push
        // for this platform presence rides under.
        Result<YouTubeOwnChannel> own = await ResolveOwnChannelCachedAsync(
            broadcasterId,
            accessToken,
            ct
        );
        if (own.IsFailure)
        {
            state.NextDueUtc = now + TransientFailureBackoff;
            return;
        }

        IApplicationDbContext db = services.GetRequiredService<IApplicationDbContext>();
        Channel? primary = await db.Channels.FirstOrDefaultAsync(c => c.Id == broadcasterId, ct);
        if (primary is null)
        {
            state.NextDueUtc = now + TransientFailureBackoff;
            return;
        }

        IPlatformChannelProvisioner provisioner =
            services.GetRequiredService<IPlatformChannelProvisioner>();
        Guid? provisionedId = await provisioner.GetOrCreateAsync(
            primary.OwnerUserId,
            AuthEnums.Platform.YouTube,
            own.Value.ChannelId,
            own.Value.Title,
            ct
        );
        if (provisionedId is not { } tenantId)
        {
            // The streamer deleted their YouTube channel.
            state.NextDueUtc = now + TransientFailureBackoff;
            return;
        }

        // Every active broadcast is tracked and paged independently — a channel running two concurrent
        // encoders must never have the second one silently dropped.
        foreach (YouTubeActiveChat chat in active.Value)
            state.Broadcasts[chat.BroadcastId] = new() { LiveChatId = chat.LiveChatId };

        state.SetTenant(tenantId, own.Value.ChannelId);
        state.StaleLiveChecked = true; // live now — the crash-recovery sweep is moot for this state.
        state.NextDueUtc = now; // read the bootstrap page(s) on the next due pass, immediately.
        // The send path (YouTubeChatPlatform) designates the FIRST resolved broadcast as the primary chat
        // to write into — YouTube has no notion of "the" chat across concurrent broadcasts.
        _sessions.SetLive(tenantId, broadcasterId, active.Value[0].LiveChatId);
        // Lines dropped while offline left a notice in the streamer's inbox; the live chat clears it.
        if (_sessions.ReleaseOfflineSendNotice(tenantId))
            await services
                .GetRequiredService<IEventBus>()
                .PublishAsync(
                    new YouTubeChatSendResumedEvent
                    {
                        BroadcasterId = broadcasterId,
                        OccurredAt = _timeProvider.GetUtcNow(),
                    },
                    ct
                );
        // The dashboard's platformsLive reads the tenant row — stamp it live alongside the session.
        Channel? started = await SetTenantLiveAsync(db, tenantId, live: true, ct);
        if (started is not null)
            await PublishOnlineAsync(services, started, active.Value[0], ct);
        else
            await RestoreLiveContextAsync(services, db, tenantId, ct);

        // Publish an initial viewer-count sample per broadcast that already carries one, from the SAME
        // read that just resolved liveness — no extra API call needed for this first sample.
        await PublishViewerSamplesAsync(services, state, active.Value, ct);
        state.NextViewerSampleUtc = now + LivenessInterval;

        _logger.LogInformation(
            "YouTube live chat opened for {BroadcasterId} (tenant {TenantId}, {Count} broadcast(s))",
            broadcasterId,
            tenantId,
            active.Value.Count
        );
    }

    /// <summary>Resolves the caller's own YouTube channel identity, cached for
    /// <see cref="OwnChannelCacheDuration"/> per broadcaster — the identity cannot change mid-connection,
    /// so repeated liveness transitions within the window must not re-burn quota re-fetching it.</summary>
    private async Task<Result<YouTubeOwnChannel>> ResolveOwnChannelCachedAsync(
        Guid broadcasterId,
        string accessToken,
        CancellationToken ct
    )
    {
        string key = $"youtube-own-channel:{broadcasterId}";
        if (_cache.TryGetValue(key, out YouTubeOwnChannel? cached) && cached is not null)
            return Result.Success(cached);

        Result<YouTubeOwnChannel> result = await _client.GetOwnChannelAsync(accessToken, ct);
        if (result.IsSuccess)
            _cache.Set(key, result.Value, OwnChannelCacheDuration);
        return result;
    }

    private async Task ReadPagesAsync(
        IServiceProvider services,
        Guid broadcasterId,
        PollState state,
        string accessToken,
        DateTime now,
        CancellationToken ct
    )
    {
        List<string> ended = [];
        TimeSpan? offlineBackoff = null;
        TimeSpan? minPollDelay = null;
        TimeSpan? retryDelay = null;

        foreach ((string broadcastId, BroadcastState bstate) in state.Broadcasts.ToList())
        {
            Result<YouTubeLiveChatPage> page = await _client.ListMessagesAsync(
                accessToken,
                bstate.LiveChatId,
                bstate.PageToken,
                ct
            );

            // Only a gone chat or a lost scope ends the broadcast; a quota or server error keeps it live
            // and retries from the same cursor, so no line typed during the gap is lost.
            if (page is { IsFailure: true, ErrorCode: QuotaExceeded })
            {
                retryDelay = QuotaBackoff;
                await NoteQuotaExhaustedAsync(services, broadcasterId, state, ct);
                continue;
            }

            if (page is { IsFailure: true, ErrorCode: not ("NOT_FOUND" or "MISSING_SCOPE") })
            {
                retryDelay = Max(retryDelay ?? TimeSpan.Zero, TransientFailureBackoff);
                continue;
            }

            if (page.IsFailure)
            {
                ended.Add(broadcastId);
                TimeSpan thisBackoff = page.ErrorCode switch
                {
                    // The broadcast ended (or the chat id went stale) — a normal end, cheapest backoff.
                    "NOT_FOUND" => LivenessInterval,
                    "MISSING_SCOPE" => MissingScopeBackoff,
                    _ => TransientFailureBackoff,
                };
                offlineBackoff =
                    offlineBackoff is { } existing && existing > thisBackoff
                        ? existing
                        : thisBackoff;
                if (page.ErrorCode == "NOT_FOUND")
                    _logger.LogInformation(
                        "YouTube live chat closed for tenant {TenantId} (broadcast {BroadcastId})",
                        state.TenantId,
                        broadcastId
                    );
                continue;
            }

            await NoteQuotaRestoredAsync(services, broadcasterId, state, ct);
            string? previousToken = bstate.PageToken;
            bstate.PageToken = page.Value.NextPageToken;
            TimeSpan pollDelay = TimeSpan.FromMilliseconds(page.Value.PollingIntervalMs);
            minPollDelay =
                minPollDelay is { } existingDelay && existingDelay < pollDelay
                    ? existingDelay
                    : pollDelay;

            // The FIRST page of a chat session returns recent history, not new messages — consume only
            // the paging cursor so a (re)start never floods the live feed or the journal with old lines.
            if (previousToken is null)
                continue;
            if (page.Value.Messages.Count == 0)
                continue;

            await PublishNewMessagesAsync(services, state, page.Value.Messages, ct);
        }

        foreach (string endedId in ended)
            state.Broadcasts.Remove(endedId);

        if (state.Broadcasts.Count == 0)
        {
            // Every tracked broadcast just ended in this pass — the transition-to-offline cleanup must
            // still run even though IsLive already reads false (the ended entries were just removed).
            await GoOfflineAsync(
                services,
                state,
                now + (offlineBackoff ?? LivenessInterval),
                ct,
                wasLive: true
            );
            return;
        }

        if (now >= state.NextViewerSampleUtc)
            await SampleViewerCountsAsync(services, state, accessToken, now, ct);

        TimeSpan nextDelay = Max(minPollDelay ?? LivePollFloor, LivePollFloor);
        state.NextDueUtc = now + Max(nextDelay, retryDelay ?? TimeSpan.Zero);
    }

    /// <summary>The concurrent-viewer sampler: re-reads every tracked broadcast's
    /// <c>liveStreamingDetails.concurrentViewers</c> and journals one <see cref="StreamViewerCountSampledEvent"/>
    /// per broadcast that reports a count. Runs on the same ~2-minute cadence as the Twitch/Kick viewer
    /// pollers, independent of the (much faster) chat-page cadence.</summary>
    private async Task SampleViewerCountsAsync(
        IServiceProvider services,
        PollState state,
        string accessToken,
        DateTime now,
        CancellationToken ct
    )
    {
        state.NextViewerSampleUtc = now + LivenessInterval;

        Result<IReadOnlyList<YouTubeActiveChat>> active = await _client.GetActiveLiveChatsAsync(
            accessToken,
            ct
        );
        if (active.IsFailure)
            return;

        await PublishViewerSamplesAsync(services, state, active.Value, ct);
    }

    private static async Task PublishViewerSamplesAsync(
        IServiceProvider services,
        PollState state,
        IReadOnlyList<YouTubeActiveChat> chats,
        CancellationToken ct
    )
    {
        IEventBus? bus = null;
        foreach (YouTubeActiveChat chat in chats)
        {
            if (!state.Broadcasts.ContainsKey(chat.BroadcastId))
                continue;
            if (chat.ConcurrentViewers is not { } count)
                continue;

            bus ??= services.GetRequiredService<IEventBus>();
            await bus.PublishAsync(
                new StreamViewerCountSampledEvent
                {
                    BroadcasterId = state.TenantId,
                    ViewerCount = (int)Math.Min(count, int.MaxValue),
                    StreamId = chat.BroadcastId,
                },
                ct
            );
        }
    }

    /// <summary>Publishes the moderation event a control notice stands for; a notice with no mapping is dropped.</summary>
    private static async Task PublishControlNoticeAsync(
        YouTubeLiveChatMessage message,
        Guid tenantId,
        IEventBus bus,
        IYouTubeSuperStickerAssetResolver stickerAssetResolver,
        CancellationToken ct
    )
    {
        if (
            await YouTubeLiveChatEventTranslator.TranslateAsync(
                message,
                tenantId,
                stickerAssetResolver,
                ct
            ) is
            { } moderationEvent
        )
            await bus.PublishAsync(moderationEvent, ct);
    }

    private static async Task PublishNewMessagesAsync(
        IServiceProvider services,
        PollState state,
        IReadOnlyList<YouTubeLiveChatMessage> messages,
        CancellationToken ct
    )
    {
        IApplicationDbContext db = services.GetRequiredService<IApplicationDbContext>();
        IEventBus bus = services.GetRequiredService<IEventBus>();
        IChannelRegistry registry = services.GetRequiredService<IChannelRegistry>();
        IBotSelfEchoGuard selfEchoGuard = services.GetRequiredService<IBotSelfEchoGuard>();
        NomNomzBot.Application.Chat.Services.IChatRelayAccountService relays =
            services.GetRequiredService<NomNomzBot.Application.Chat.Services.IChatRelayAccountService>();
        IYouTubeSuperStickerAssetResolver stickerAssetResolver =
            services.GetRequiredService<IYouTubeSuperStickerAssetResolver>();
        NomNomzBot.Application.Chat.Services.IChatColorAssignmentService colors =
            services.GetRequiredService<NomNomzBot.Application.Chat.Services.IChatColorAssignmentService>();
        // Blacklisted chatters (J.12) are dropped HERE, before the bus fan-out.
        ConcurrentDictionary<string, string>? standings = registry
            .Get(state.TenantId)
            ?.ModerationStandings;

        // Safety net against page overlap: anything already persisted has already been broadcast.
        List<string> pageIds = [.. messages.Select(m => m.Id)];
        List<string> existing = await db
            .ChatMessages.Where(m => pageIds.Contains(m.Id))
            .Select(m => m.Id)
            .ToListAsync(ct);
        HashSet<string> seen = [.. existing];

        foreach (YouTubeLiveChatMessage message in messages)
        {
            if (string.IsNullOrEmpty(message.Id) || !seen.Add(message.Id))
                continue;
            if (
                standings?.GetValueOrDefault($"youtube:{message.AuthorChannelId}")
                == Domain.Moderation.Entities.ModerationStanding.Blacklisted
            )
                continue;

            // S009 — a line the bot itself typed (a dedicated bot account, or a marked line on the
            // self-host owner account) must never re-enter as a fresh command trigger.
            bool isBotLine = await selfEchoGuard.ShouldSuppressAsync(
                state.TenantId,
                AuthEnums.Platform.YouTube,
                message.AuthorChannelId,
                message.DisplayText,
                ct
            );

            // A deleted line, a ban, a poll or any other control notice is never a chat line: it must not
            // show in chat, count toward metrics, or run a command. Moderation notices reach the bus as
            // the canonical moderation events instead.
            if (!YouTubeLiveChatEventTranslator.IsChatLine(message.SnippetType))
            {
                if (isBotLine)
                    continue;

                await PublishControlNoticeAsync(
                    message,
                    state.TenantId,
                    bus,
                    stickerAssetResolver,
                    ct
                );
                continue;
            }

            string text = message.DisplayText;
            if (isBotLine)
                text = BotEmittedLine.Clean(text);

            ChatMessageReceivedEvent received = new()
            {
                BroadcasterId = state.TenantId,
                Provider = AuthEnums.Platform.YouTube,
                OccurredAt = message.PublishedAt,
                MessageId = message.Id,
                TwitchBroadcasterId = state.ExternalChannelId!,
                UserId = message.AuthorChannelId,
                UserDisplayName = message.AuthorDisplayName,
                // YouTube has no login concept — the lowercased display name is the denormalized handle.
                UserLogin = message.AuthorDisplayName.ToLowerInvariant(),
                Message = text,
                Fragments = [new() { Type = "text", Text = text }],
                ColorHex = await colors.ResolveAsync(
                    state.TenantId,
                    "youtube",
                    message.AuthorChannelId,
                    null,
                    ct
                ),
                Badges = PlatformChatBadges.ForYouTube(
                    message.IsOwner,
                    message.IsModerator,
                    message.IsMember,
                    message.IsVerified
                ),
                IsSubscriber = message.IsMember,
                IsVip = false,
                IsModerator = message.IsModerator,
                IsBroadcaster = message.IsOwner,
                IsYouTubeChannelVerified = message.IsVerified,
            };

            if (isBotLine)
            {
                await bus.PublishAsync(BotChatLineReceivedEvent.Of(received), ct);
                continue;
            }

            // A relay account copies chat from another platform: its line is shown, never counted or run.
            if (
                await relays.IsRelayAsync(
                    state.TenantId,
                    AuthEnums.Platform.YouTube,
                    message.AuthorChannelId,
                    ct
                )
            )
            {
                await bus.PublishAsync(RelayedChatMessageReceivedEvent.Of(received), ct);
                continue;
            }

            await bus.PublishAsync(received, ct);

            // S030-a — a super chat / super sticker / new sponsor / milestone / gift message is ALSO a
            // supporter event: translate it to the same canonical event Twitch/Kick publish for the
            // equivalent concept, alongside (never instead of) the plain chat-message publish above.
            if (message.MembershipGiftingDetails is not null)
                state.GifterNames[message.Id] = message.AuthorDisplayName;
            string? gifterDisplayName = message.GiftMembershipReceivedDetails switch
            {
                { } giftReceived => state.GifterNames.GetValueOrDefault(
                    giftReceived.AssociatedMembershipGiftingMessageId
                ),
                _ => null,
            };

            if (
                await YouTubeLiveChatEventTranslator.TranslateAsync(
                    message,
                    state.TenantId,
                    stickerAssetResolver,
                    ct,
                    gifterDisplayName
                ) is
                { } supporterEvent
            )
                await bus.PublishAsync(supporterEvent, ct);

            if (
                YouTubeLiveChatEventTranslator.TranslateGiftedSubscription(
                    message,
                    state.TenantId
                ) is
                { } giftedSubscription
            )
                await bus.PublishAsync(giftedSubscription, ct);
        }
    }

    /// <summary>
    /// Drops the poll state offline AND clears the send path's session AND un-stamps the tenant row's
    /// <c>IsLive</c> in the same stroke — the dashboard must never keep showing a platform we stopped
    /// tracking (chat ended, token lost) as live.
    /// </summary>
    private async Task GoOfflineAsync(
        IServiceProvider services,
        PollState state,
        DateTime nextDueUtc,
        CancellationToken ct,
        bool? wasLive = null
    )
    {
        if (wasLive ?? state.IsLive)
        {
            _sessions.SetOffline(state.TenantId);
            IApplicationDbContext db = services.GetRequiredService<IApplicationDbContext>();
            Channel? ended = await SetTenantLiveAsync(db, state.TenantId, live: false, ct);
            if (ended is not null)
                await PublishOfflineAsync(services, ended, ct);
        }
        state.GoOffline(nextDueUtc);
    }

    /// <summary>Persists the platform tenant's live flag. Returns the row only when the flag really
    /// changed, so each transition is announced once (a restart mid-stream finds it already live).</summary>
    private static async Task<Channel?> SetTenantLiveAsync(
        IApplicationDbContext db,
        Guid tenantId,
        bool live,
        CancellationToken ct
    )
    {
        Channel? tenant = await db.Channels.FirstOrDefaultAsync(c => c.Id == tenantId, ct);
        if (tenant is null || tenant.IsLive == live)
            return null;
        tenant.IsLive = live;
        await db.SaveChangesAsync(ct);
        return tenant;
    }

    // The same canonical events Twitch EventSub and the Kick webhook publish, so the stream session,
    // event responses, Discord go-live, timers and recap all react to YouTube too.
    private async Task PublishOnlineAsync(
        IServiceProvider services,
        Channel tenant,
        YouTubeActiveChat broadcast,
        CancellationToken ct
    )
    {
        DateTimeOffset now = _timeProvider.GetUtcNow();
        string? broadcastTitle = broadcast.Title;
        await services
            .GetRequiredService<IEventBus>()
            .PublishAsync(
                new ChannelOnlineEvent
                {
                    Provider = AuthEnums.Platform.YouTube,
                    BroadcasterId = tenant.Id,
                    OccurredAt = now,
                    BroadcasterDisplayName = tenant.Name,
                    StreamTitle = broadcastTitle ?? tenant.Title ?? string.Empty,
                    GameName = tenant.GameName ?? string.Empty,
                    // A stream that began before the bot noticed keeps its real start, so uptime is right.
                    StartedAt = broadcast.StartedAt ?? now,
                },
                ct
            );
    }

    // After a restart mid-stream the stream is not announced again, but timers, uptime and the
    // first-chat trigger read the in-memory live state, so it is rebuilt from the open stream row.
    private static async Task RestoreLiveContextAsync(
        IServiceProvider services,
        IApplicationDbContext db,
        Guid tenantId,
        CancellationToken ct
    )
    {
        Channel? tenant = await db.Channels.FirstOrDefaultAsync(c => c.Id == tenantId, ct);
        if (tenant is null)
            return;
        ChannelContext? ctx = await services
            .GetRequiredService<IChannelRegistry>()
            .GetOrCreateAsync(tenantId, tenant.ExternalChannelId, tenant.Name, ct);
        if (ctx.IsLive)
            return;
        Domain.Stream.Entities.Stream? open = await db
            .Streams.Where(s => s.ChannelId == tenantId && s.EndedAt == null)
            .OrderByDescending(s => s.StartedAt)
            .FirstOrDefaultAsync(ct);
        ctx.IsLive = true;
        ctx.CurrentStreamId = open?.Id;
        ctx.WentLiveAt = open?.StartedAt;
    }

    private async Task PublishOfflineAsync(
        IServiceProvider services,
        Channel tenant,
        CancellationToken ct
    )
    {
        IChannelRegistry registry = services.GetRequiredService<IChannelRegistry>();
        DateTimeOffset now = _timeProvider.GetUtcNow();
        await services
            .GetRequiredService<IEventBus>()
            .PublishAsync(
                new ChannelOfflineEvent
                {
                    Provider = AuthEnums.Platform.YouTube,
                    BroadcasterId = tenant.Id,
                    OccurredAt = now,
                    BroadcasterDisplayName = tenant.Name,
                    StreamDuration = StreamRunTime.Between(registry, tenant.Id, now),
                    StreamStartedAt = StreamRunTime.StartOf(registry, tenant.Id),
                },
                ct
            );
    }

    /// <summary>Tells the streamer once per outage that the YouTube quota is used up; the inbox shows it until
    /// <see cref="NoteQuotaRestoredAsync"/> clears it.</summary>
    private async Task NoteQuotaExhaustedAsync(
        IServiceProvider services,
        Guid broadcasterId,
        PollState state,
        CancellationToken ct
    )
    {
        if (state.QuotaExhausted)
            return;
        state.QuotaExhausted = true;
        _logger.LogWarning(
            "YouTube API quota used up for {BroadcasterId} — reads pause until Google resets it",
            broadcasterId
        );
        await services
            .GetRequiredService<IEventBus>()
            .PublishAsync(
                new YouTubeQuotaExhaustedEvent
                {
                    BroadcasterId = broadcasterId,
                    OccurredAt = _timeProvider.GetUtcNow(),
                },
                ct
            );
    }

    /// <summary>The first read that works after an outage clears the inbox item, once.</summary>
    private async Task NoteQuotaRestoredAsync(
        IServiceProvider services,
        Guid broadcasterId,
        PollState state,
        CancellationToken ct
    )
    {
        if (!state.QuotaExhausted)
            return;
        state.QuotaExhausted = false;
        await services
            .GetRequiredService<IEventBus>()
            .PublishAsync(
                new YouTubeQuotaRestoredEvent
                {
                    BroadcasterId = broadcasterId,
                    OccurredAt = _timeProvider.GetUtcNow(),
                },
                ct
            );
    }

    private static TimeSpan Max(TimeSpan a, TimeSpan b) => a >= b ? a : b;

    /// <summary>Mutable per-broadcaster cursor: offline (liveness probing) or live (one entry per tracked
    /// active broadcast, each with its own paging cursor).</summary>
    private sealed class PollState
    {
        public DateTime NextDueUtc { get; set; } = DateTime.MinValue;
        public DateTime NextViewerSampleUtc { get; set; } = DateTime.MinValue;
        public Guid TenantId { get; private set; }
        public string? ExternalChannelId { get; private set; }
        public Dictionary<string, BroadcastState> Broadcasts { get; } = [];

        /// <summary>Crash-recovery guard: true once a stale IsLive tenant row has been swept (or the
        /// channel went live, which supersedes the sweep).</summary>
        public bool StaleLiveChecked { get; set; }

        /// <summary>True while Google refuses reads for a used-up quota, so the outage is announced once.</summary>
        public bool QuotaExhausted { get; set; }

        /// <summary>Gift batch message id → gifter name, so each recipient line can name its gifter.</summary>
        public Dictionary<string, string> GifterNames { get; } = [];

        public bool IsLive => Broadcasts.Count > 0;

        public void SetTenant(Guid tenantId, string externalChannelId)
        {
            TenantId = tenantId;
            ExternalChannelId = externalChannelId;
        }

        public void GoOffline(DateTime nextDueUtc)
        {
            Broadcasts.Clear();
            GifterNames.Clear();
            NextDueUtc = nextDueUtc;
        }
    }

    /// <summary>One tracked active broadcast's live-chat id and paging cursor.</summary>
    private sealed class BroadcastState
    {
        public required string LiveChatId { get; init; }
        public string? PageToken { get; set; }
    }
}
