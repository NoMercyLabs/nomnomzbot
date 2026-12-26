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
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Platform.Enums;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// The WebSocket EventSub transport (lite / self-host, twitch-eventsub §3.3). Owns the wire.
/// <para>
/// Twitch forbids subscriptions created by different users on one WebSocket session
/// ("websocket transport cannot have subscriptions created by different users"), so the transport keeps ONE
/// <see cref="WsSession"/> per token owner (<see cref="EventSubOwnerKeys"/>): the bot's session carries every
/// channel's chat-read topics (bot token), and each broadcaster gets their own session for their authorized
/// topics (that broadcaster's token). Each session owns its own <see cref="ClientWebSocket"/> to
/// <c>wss://eventsub.wss.twitch.tv/ws</c>, receive loop, keepalive-timeout detection, and reconnect with
/// exponential backoff + jitter. Subscription create/delete/list ride the shared
/// <see cref="ITwitchHelixTransport"/> (auth header, resilience, rate limiting layered there).
/// </para>
/// <para>
/// The socket is created through a <see cref="IWebSocketChannelFactory"/> seam so tests drive the lifecycle over
/// an in-memory channel without touching Twitch. Lifecycle decisions (when to (re)register, the post-welcome
/// reconcile) belong to the hosted service via <see cref="IEventSubNotificationSink"/>, which the transport calls
/// with the owner key so the service re-registers only that session's slice.
/// </para>
/// </summary>
public sealed class WebSocketEventSubTransport : IEventSubTransport, IViewerEventSubSessions
{
    private readonly IOutboundSanctionAccessor _sanctions;

    private const string DefaultWsUrl =
        "wss://eventsub.wss.twitch.tv/ws?keepalive_timeout_seconds=30";

    // Twitch's EventSub frames are snake_case (message_type, reconnect_url, keepalive_timeout_seconds, …);
    // the wire DTOs are PascalCase, so the snake_case naming policy + case-insensitivity binds them.
    private static readonly JsonSerializerOptions WireJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private readonly IWebSocketChannelFactory _channelFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventSubConditionBuilder _conditionBuilder;
    private readonly TimeProvider _clock;
    private readonly ILogger<WebSocketEventSubTransport> _logger;

    // One live WebSocket session per token owner (bot + one per broadcaster). Keyed by EventSubOwnerKeys.
    private readonly ConcurrentDictionary<string, WsSession> _sessions = new();
    private IEventSubNotificationSink? _sink;

    // Sessions that are not the bot pipeline's (a viewer reading an off-bot channel) forward to their own sink.
    private readonly ConcurrentDictionary<string, IEventSubNotificationSink> _ownerSinks = new();

    public WebSocketEventSubTransport(
        IWebSocketChannelFactory channelFactory,
        IServiceScopeFactory scopeFactory,
        IEventSubConditionBuilder conditionBuilder,
        TimeProvider clock,
        ILogger<WebSocketEventSubTransport> logger,
        IOutboundSanctionAccessor sanctions
    )
    {
        _sanctions = sanctions;
        _channelFactory = channelFactory;
        _scopeFactory = scopeFactory;
        _conditionBuilder = conditionBuilder;
        _clock = clock;
        _logger = logger;
    }

    // The Helix transport is SCOPED (it reads the per-request DbContext for token resolution); this transport
    // is a SINGLETON, so it resolves a fresh Helix client inside a short-lived scope per subscription call
    // rather than capturing one (which ValidateScopes rightly rejects).
    private async Task<TResult> WithHelixAsync<TResult>(
        Func<ITwitchHelixTransport, Task<TResult>> call
    )
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        ITwitchHelixTransport helix =
            scope.ServiceProvider.GetRequiredService<ITwitchHelixTransport>();
        return await call(helix);
    }

    public EventSubTransportKind Kind => EventSubTransportKind.WebSocket;

    /// <summary>The bot session's current id (null until its welcome). Back-compat for health + tests.</summary>
    public string? SessionId =>
        _sessions.TryGetValue(EventSubOwnerKeys.Bot, out WsSession? bot) switch
        {
            true => bot.SessionId,
            false => _sessions.Values.Select(s => s.SessionId).FirstOrDefault(id => id is not null),
        };

    /// <summary>The live session id for a token owner, or null when no session is currently open for it.</summary>
    public string? CurrentSessionId(string ownerKey) =>
        _sessions.TryGetValue(ownerKey, out WsSession? session) ? session.SessionId : null;

    /// <summary>When any session last reconnected (null if never).</summary>
    public DateTimeOffset? LastReconnectAt =>
        _sessions
            .Values.Select(s => s.LastReconnectAt)
            .Where(t => t is not null)
            .DefaultIfEmpty(null)
            .Max();

    /// <summary>
    /// Every token-owner key with a session ever opened this process (bot + one per broadcaster),
    /// snapshotted at call time. Used by <see cref="ReconnectAsync"/> callers (twitch-eventsub §7 hardening) to
    /// re-open EVERY owner's session after a full transport restart — not just the bot's default session.
    /// </summary>
    public IReadOnlyCollection<string> KnownOwnerKeys => [.. _sessions.Keys];

    /// <summary>
    /// The base (pre-jitter) backoff delay scheduled before each reconnect attempt for the given owner's
    /// session, in issue order (e.g. 1s, 2s, 4s, 8s, … capped at 64s). Diagnostic + test seam: full jitter makes
    /// the ACTUAL delay random, but the doubling schedule itself is deterministic and worth asserting on.
    /// </summary>
    public IReadOnlyList<TimeSpan> GetBackoffScheduleForOwner(string ownerKey) =>
        _sessions.TryGetValue(ownerKey, out WsSession? session) ? session.BackoffSchedule : [];

    /// <summary>
    /// Binds the lifecycle sink (the hosted service). Set once before <see cref="StartAsync"/>; each session's
    /// receive loop forwards welcome / notification / revocation frames to it (welcome carries the owner key).
    /// </summary>
    public void BindSink(IEventSubNotificationSink sink) => _sink = sink;

    public Task<Result<EventSubTransportHandle>> StartAsync(CancellationToken ct = default) =>
        EnsureSessionAsync(EventSubOwnerKeys.Bot, ct);

    public async Task<Result<EventSubTransportHandle>> EnsureSessionAsync(
        string ownerKey,
        CancellationToken ct = default
    )
    {
        WsSession session = _sessions.GetOrAdd(
            ownerKey,
            key => new(key, _channelFactory, _clock, _logger, this)
        );

        Result<string> sessionId = await session.EnsureStartedAsync(ct);
        return sessionId.IsFailure switch
        {
            true => Result.Failure<EventSubTransportHandle>(
                sessionId.ErrorMessage!,
                sessionId.ErrorCode
            ),
            false => Result.Success(
                new EventSubTransportHandle { Kind = Kind, SessionId = sessionId.Value }
            ),
        };
    }

    public async Task<Result<TwitchSubscriptionResult>> CreateSubscriptionAsync(
        EventSubSubscriptionRequest request,
        EventSubTransportHandle handle,
        CancellationToken ct = default
    )
    {
        // Keeping its own event subscriptions current is inherent to the bot being connected at all — the
        // broadcaster consented to it by onboarding. Named so the traffic is still attributable.
        using IDisposable sanction = _sanctions.Begin(
            OutboundSanction.PlatformConfiguration("eventsub_subscription_lifecycle")
        );

        if (handle is { Kind: EventSubTransportKind.Conduit, ConduitId: { } conduitId })
            return await CreateConduitSubscriptionAsync(request, conduitId, ct);

        if (handle.SessionId is null)
            return Result.Failure<TwitchSubscriptionResult>(
                "Cannot create a WebSocket subscription without a session id.",
                "SERVICE_UNAVAILABLE"
            );

        var body = new
        {
            type = request.EventType,
            version = request.Version,
            condition = request.Condition,
            transport = new { method = "websocket", session_id = handle.SessionId },
        };

        // Broadcaster-scoped topics ride the broadcaster's user token; app-scoped topics ride the bot/app token.
        // The caller names the owner: the streamer reads their own chat where the shared bot does not speak.
        bool needsUserToken = request.UserAccessTokenOwner switch
        {
            null => _conditionBuilder.RequiresBroadcasterToken(request.EventType),
            { } owner => owner == EventSubTokenOwnerKind.Broadcaster,
        };
        TwitchHelixRequest helixRequest = new(
            HttpMethod.Post,
            "eventsub/subscriptions",
            // Strict: borrowing the bot token here fails the create as "subscription missing proper
            // authorization" AND binds this broadcaster's websocket to the bot user, eating one of its
            // 3 allowed transports. Fail loudly so the channel surfaces as needing a grant instead.
            needsUserToken ? TwitchHelixAuth.UserStrict : TwitchHelixAuth.App,
            needsUserToken ? request.BroadcasterId : null,
            Body: body
        );

        Result<TwitchEventSubWireSubscription> sent = await WithHelixAsync(helix =>
            helix.SendWithResultAsync<TwitchEventSubWireSubscription>(helixRequest, ct)
        );
        if (sent.IsFailure)
            return Result.Failure<TwitchSubscriptionResult>(
                sent.ErrorMessage!,
                sent.ErrorCode,
                sent.ErrorDetail
            );

        TwitchEventSubWireSubscription wire = sent.Value;
        return Result.Success(
            new TwitchSubscriptionResult
            {
                TwitchSubscriptionId = wire.Id ?? string.Empty,
                Type = wire.Type ?? request.EventType,
                Version = wire.Version ?? request.Version,
                Status = wire.Status ?? "enabled",
                Cost = wire.Cost ?? 0,
                SessionId = handle.SessionId,
            }
        );
    }

    /// <summary>
    /// Creates the subscription on the conduit (twitch-eventsub §10). Twitch only accepts a conduit transport on
    /// the app access token; the user authorization it checks is the grant the broadcaster (or, for chat, the
    /// bot plus the broadcaster's <c>channel:bot</c> or the bot's moderator status) gave this client id.
    /// </summary>
    private async Task<Result<TwitchSubscriptionResult>> CreateConduitSubscriptionAsync(
        EventSubSubscriptionRequest request,
        string conduitId,
        CancellationToken ct
    )
    {
        var body = new
        {
            type = request.EventType,
            version = request.Version,
            condition = request.Condition,
            transport = new { method = "conduit", conduit_id = conduitId },
        };

        TwitchHelixRequest helixRequest = new(
            HttpMethod.Post,
            "eventsub/subscriptions",
            TwitchHelixAuth.BotApp,
            Body: body
        );

        Result<TwitchEventSubWireSubscription> sent = await WithHelixAsync(helix =>
            helix.SendWithResultAsync<TwitchEventSubWireSubscription>(helixRequest, ct)
        );
        if (sent.IsFailure)
            return Result.Failure<TwitchSubscriptionResult>(
                sent.ErrorMessage!,
                sent.ErrorCode,
                sent.ErrorDetail
            );

        TwitchEventSubWireSubscription wire = sent.Value;
        return Result.Success(
            new TwitchSubscriptionResult
            {
                TwitchSubscriptionId = wire.Id ?? string.Empty,
                Type = wire.Type ?? request.EventType,
                Version = wire.Version ?? request.Version,
                Status = wire.Status ?? "enabled",
                Cost = wire.Cost ?? 0,
                ConduitId = conduitId,
            }
        );
    }

    public async Task<Result> DeleteConduitSubscriptionAsync(
        string twitchSubscriptionId,
        CancellationToken ct = default
    )
    {
        using IDisposable sanction = _sanctions.Begin(
            OutboundSanction.PlatformConfiguration("eventsub_subscription_lifecycle")
        );

        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "eventsub/subscriptions",
            TwitchHelixAuth.BotApp,
            Query: [new("id", twitchSubscriptionId)]
        );

        Result deleted = await WithHelixAsync(helix => helix.SendAsync(request, ct));
        return (deleted is { IsFailure: true, ErrorCode: TwitchErrorCodes.NotFound }) switch
        {
            true => Result.Success(),
            false => deleted,
        };
    }

    public async Task<Result> DeleteSubscriptionAsync(
        string twitchSubscriptionId,
        Guid? ownerBroadcasterId = null,
        CancellationToken ct = default
    )
    {
        using IDisposable sanction = _sanctions.Begin(
            OutboundSanction.PlatformConfiguration("eventsub_subscription_lifecycle")
        );

        // Sign the delete with the SAME identity that created the subscription. Twitch scopes this endpoint
        // to the calling token's own user: deleting a broadcaster-owned subscription with the bot token is
        // not "already gone", it is "not yours", and both answer 404.
        TwitchHelixRequest request = new(
            HttpMethod.Delete,
            "eventsub/subscriptions",
            ownerBroadcasterId is null ? TwitchHelixAuth.App : TwitchHelixAuth.UserStrict,
            ownerBroadcasterId,
            Query: [new("id", twitchSubscriptionId)]
        );

        Result deleted = await WithHelixAsync(helix => helix.SendAsync(request, ct));
        // A 404 means it is already gone — idempotent success.
        if (deleted is { IsFailure: true, ErrorCode: TwitchErrorCodes.NotFound })
            return Result.Success();
        return deleted;
    }

    public async Task<Result<IReadOnlyList<TwitchSubscriptionResult>>> ListSubscriptionsAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        List<TwitchSubscriptionResult> all = [];
        string? cursor = null;

        do
        {
            List<KeyValuePair<string, string>> query = [];
            if (cursor is not null)
                query.Add(new("after", cursor));

            // Twitch returns only the subscriptions belonging to the CALLING token's user. Listing with the
            // bot/app token therefore reports zero broadcaster-owned subscriptions no matter how many exist,
            // so reconcile concludes they are all missing and re-creates them — 409 conflict, every pass.
            TwitchHelixRequest request = new(
                HttpMethod.Get,
                "eventsub/subscriptions",
                TwitchHelixAuth.UserStrict,
                broadcasterId,
                Query: query.Count > 0 ? query : null
            );

            Result<TwitchPage<TwitchEventSubWireSubscription>> page = await WithHelixAsync(helix =>
                helix.GetPageAsync<TwitchEventSubWireSubscription>(request, ct)
            );
            if (page.IsFailure)
                return Result.Failure<IReadOnlyList<TwitchSubscriptionResult>>(
                    page.ErrorMessage!,
                    page.ErrorCode,
                    page.ErrorDetail
                );

            foreach (TwitchEventSubWireSubscription wire in page.Value.Items)
                all.Add(ToResult(wire));

            cursor = page.Value.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));

        return Result.Success<IReadOnlyList<TwitchSubscriptionResult>>(all);
    }

    public Task<Result<TwitchSubscriptionResult?>> GetSubscriptionAsync(
        string twitchSubscriptionId,
        Guid? ownerBroadcasterId = null,
        CancellationToken ct = default
    ) =>
        // Same identity rule as DeleteSubscriptionAsync: Twitch lists only the calling token's own
        // subscriptions, so the lookup is signed as the user that created it.
        GetByIdAsync(
            new TwitchHelixRequest(
                HttpMethod.Get,
                "eventsub/subscriptions",
                ownerBroadcasterId is null ? TwitchHelixAuth.App : TwitchHelixAuth.UserStrict,
                ownerBroadcasterId,
                Query: [new("subscription_id", twitchSubscriptionId)]
            ),
            ct
        );

    public Task<Result<TwitchSubscriptionResult?>> GetConduitSubscriptionAsync(
        string twitchSubscriptionId,
        CancellationToken ct = default
    ) =>
        GetByIdAsync(
            new TwitchHelixRequest(
                HttpMethod.Get,
                "eventsub/subscriptions",
                TwitchHelixAuth.BotApp,
                Query: [new("subscription_id", twitchSubscriptionId)]
            ),
            ct
        );

    private async Task<Result<TwitchSubscriptionResult?>> GetByIdAsync(
        TwitchHelixRequest request,
        CancellationToken ct
    )
    {
        Result<TwitchPage<TwitchEventSubWireSubscription>> page = await WithHelixAsync(helix =>
            helix.GetPageAsync<TwitchEventSubWireSubscription>(request, ct)
        );
        if (page.IsFailure)
            return Result.Failure<TwitchSubscriptionResult?>(
                page.ErrorMessage!,
                page.ErrorCode,
                page.ErrorDetail
            );

        TwitchEventSubWireSubscription? wire = page.Value.Items.FirstOrDefault();
        return Result.Success(wire is null ? null : ToResult(wire));
    }

    private static TwitchSubscriptionResult ToResult(TwitchEventSubWireSubscription wire) =>
        new()
        {
            TwitchSubscriptionId = wire.Id ?? string.Empty,
            Type = wire.Type ?? string.Empty,
            Version = wire.Version ?? "1",
            Status = wire.Status ?? "enabled",
            Cost = wire.Cost ?? 0,
            SessionId = wire.Transport?.SessionId,
            ConduitId = wire.Transport?.ConduitId,
            Condition = wire.Condition,
        };

    public async Task<
        Result<IReadOnlyList<TwitchSubscriptionResult>>
    > ListConduitSubscriptionsAsync(string twitchUserId, CancellationToken ct = default)
    {
        List<TwitchSubscriptionResult> all = [];
        string? cursor = null;
        do
        {
            List<KeyValuePair<string, string>> query = [new("user_id", twitchUserId)];
            if (cursor is not null)
                query.Add(new("after", cursor));

            TwitchHelixRequest request = new(
                HttpMethod.Get,
                "eventsub/subscriptions",
                TwitchHelixAuth.BotApp,
                Query: query
            );
            Result<TwitchPage<TwitchEventSubWireSubscription>> page = await WithHelixAsync(helix =>
                helix.GetPageAsync<TwitchEventSubWireSubscription>(request, ct)
            );
            if (page.IsFailure)
                return Result.Failure<IReadOnlyList<TwitchSubscriptionResult>>(
                    page.ErrorMessage!,
                    page.ErrorCode,
                    page.ErrorDetail
                );

            foreach (TwitchEventSubWireSubscription wire in page.Value.Items)
                if (wire.Transport?.ConduitId is not null)
                    all.Add(ToResult(wire));

            cursor = page.Value.NextCursor;
        } while (!string.IsNullOrEmpty(cursor));

        return Result.Success<IReadOnlyList<TwitchSubscriptionResult>>(all);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        List<WsSession> sessions = [.. _sessions.Values];
        _sessions.Clear();
        foreach (WsSession session in sessions)
            await session.StopAsync();
    }

    // ── Viewer sessions (IViewerEventSubSessions) ───────────────────────────────

    public async Task<Result<string>> OpenAsync(
        string ownerKey,
        IEventSubNotificationSink sink,
        CancellationToken ct = default
    )
    {
        // Bound before the socket opens, so even the first welcome goes to the owner's sink.
        _ownerSinks[ownerKey] = sink;
        Result<EventSubTransportHandle> handle = await EnsureSessionAsync(ownerKey, ct);
        return handle.IsFailure switch
        {
            true => Result.Failure<string>(handle.ErrorMessage!, handle.ErrorCode),
            false => Result.Success(handle.Value.SessionId!),
        };
    }

    public async Task<Result<string>> SubscribeAsViewerAsync(
        Guid viewerUserId,
        string sessionId,
        string eventType,
        string version,
        IReadOnlyDictionary<string, string> condition,
        CancellationToken ct = default
    )
    {
        // The viewer opened this channel's chat themself; the subscription is that action.
        using IDisposable sanction = _sanctions.Begin(
            OutboundSanction.UserAction("chat:external:read", viewerUserId)
        );

        var body = new
        {
            type = eventType,
            version,
            condition,
            transport = new { method = "websocket", session_id = sessionId },
        };
        TwitchHelixRequest request = new(
            HttpMethod.Post,
            "eventsub/subscriptions",
            TwitchHelixAuth.Operator,
            Body: body,
            OperatorUserId: viewerUserId,
            OperatorScope: TwitchScopes.UserReadChat
        );

        Result<TwitchEventSubWireSubscription> sent = await WithHelixAsync(helix =>
            helix.SendWithResultAsync<TwitchEventSubWireSubscription>(request, ct)
        );
        return sent.IsFailure switch
        {
            true => Result.Failure<string>(sent.ErrorMessage!, sent.ErrorCode, sent.ErrorDetail),
            false => Result.Success(sent.Value.Id ?? string.Empty),
        };
    }

    public async Task CloseAsync(string ownerKey)
    {
        _ownerSinks.TryRemove(ownerKey, out _);
        if (_sessions.TryRemove(ownerKey, out WsSession? session))
            await session.StopAsync();
    }

    // The owner's own sink when it has one (a viewer session), else the bot pipeline's sink.
    private IEventSubNotificationSink? SinkFor(string ownerKey) =>
        _ownerSinks.TryGetValue(ownerKey, out IEventSubNotificationSink? owner) ? owner : _sink;

    // ── Sink forwarding (called by every WsSession receive loop) ────────────────

    private Task ForwardWelcomeAsync(
        string ownerKey,
        string sessionId,
        string? handoffFromSessionId,
        CancellationToken ct
    ) =>
        SinkFor(ownerKey)?.OnSessionWelcomeAsync(sessionId, ownerKey, handoffFromSessionId, ct)
        ?? Task.CompletedTask;

    // A sink failure must never strand the session: when the answer is unknown, keep reconnecting.
    private async Task<bool> ShouldReconnectAsync(string ownerKey, CancellationToken ct)
    {
        IEventSubNotificationSink? sink = SinkFor(ownerKey);
        if (sink is null)
            return true;
        try
        {
            return await sink.ShouldReconnectAsync(ownerKey, ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "EventSub WS ({Owner}): reconnect check failed; reconnecting anyway",
                ownerKey
            );
            return true;
        }
    }

    private Task ForwardNotificationAsync(
        string ownerKey,
        string messageId,
        DateTimeOffset messageTimestamp,
        string subscriptionType,
        string subscriptionVersion,
        string subscriptionId,
        string twitchBroadcasterUserId,
        JsonElement @event,
        CancellationToken ct
    ) =>
        SinkFor(ownerKey)
            ?.OnNotificationAsync(
                messageId,
                messageTimestamp,
                subscriptionType,
                subscriptionVersion,
                subscriptionId,
                twitchBroadcasterUserId,
                @event,
                ct
            )
        ?? Task.CompletedTask;

    private Task ForwardDisconnectedAsync(
        string ownerKey,
        string? sessionId,
        string reason,
        TimeSpan nextRetryIn,
        CancellationToken ct
    ) =>
        SinkFor(ownerKey)?.OnSessionDisconnectedAsync(ownerKey, sessionId, reason, nextRetryIn, ct)
        ?? Task.CompletedTask;

    private Task ForwardRevocationAsync(
        string ownerKey,
        string twitchSubscriptionId,
        string subscriptionType,
        string status,
        string twitchBroadcasterUserId,
        CancellationToken ct
    ) =>
        SinkFor(ownerKey)
            ?.OnRevocationAsync(
                twitchSubscriptionId,
                subscriptionType,
                status,
                twitchBroadcasterUserId,
                ct
            )
        ?? Task.CompletedTask;

    // ── One WebSocket session (one token owner) ─────────────────────────────────

    /// <summary>
    /// A single WebSocket connection to Twitch EventSub for one token owner: connect, receive loop, keepalive
    /// detection, and reconnect with backoff + jitter. Forwards frames to the owning transport (which fans out to
    /// the sink), tagging the welcome with this session's <see cref="_ownerKey"/> so the hosted service
    /// re-registers only this owner's slice.
    /// </summary>
    private sealed class WsSession
    {
        private readonly string _ownerKey;
        private readonly IWebSocketChannelFactory _channelFactory;
        private readonly TimeProvider _clock;
        private readonly ILogger _logger;
        private readonly WebSocketEventSubTransport _owner;

        private readonly Lock _stateLock = new();
        private IWebSocketChannel? _channel;
        private CancellationTokenSource? _runCts;
        private Task? _receiveLoop;

        private volatile string? _sessionId;

        // The session a session_reconnect handoff replaces, carried to the welcome on the reconnect URL.
        private volatile string? _handoffFromSessionId;
        private TimeSpan _keepaliveTimeout = TimeSpan.FromSeconds(40);
        private DateTimeOffset? _lastReconnectAt;

        // Every base (pre-jitter) backoff delay scheduled so far, in issue order — the doubling schedule is
        // deterministic even though WithJitter randomizes the ACTUAL wait, so this is what a test (or an
        // operator reading diagnostics) can assert against.
        private readonly List<TimeSpan> _backoffSchedule = [];

        // Completed by the receive loop on the FIRST welcome. Shared across concurrent EnsureStartedAsync callers
        // (the hosted-service start and BotLifecycleService both open the bot session on boot) so the second
        // caller awaits the SAME signal instead of a private TCS the loop never completes — which would hang.
        private TaskCompletionSource<string>? _startWelcome;

        public WsSession(
            string ownerKey,
            IWebSocketChannelFactory channelFactory,
            TimeProvider clock,
            ILogger logger,
            WebSocketEventSubTransport owner
        )
        {
            _ownerKey = ownerKey;
            _channelFactory = channelFactory;
            _clock = clock;
            _logger = logger;
            _owner = owner;
        }

        public string? SessionId => _sessionId;
        public DateTimeOffset? LastReconnectAt => _lastReconnectAt;

        /// <summary>Snapshot of every base backoff delay scheduled so far, in issue order.</summary>
        public IReadOnlyList<TimeSpan> BackoffSchedule
        {
            get
            {
                lock (_stateLock)
                    return [.. _backoffSchedule];
            }
        }

        public async Task<Result<string>> EnsureStartedAsync(CancellationToken ct)
        {
            // Idempotent: a live session just returns its id.
            if (_sessionId is { } live)
                return Result.Success(live);

            Task<string> welcomeTask;
            lock (_stateLock)
            {
                // Won the race to a live id between the check above and the lock — reuse it.
                if (_sessionId is { } already)
                    return Result.Success(already);

                // Start the receive loop on first entry; concurrent callers fall through to await the SAME
                // welcome the loop will complete (a private TCS would never be signaled → the caller hangs).
                if (_receiveLoop is null || _startWelcome is null)
                {
                    _startWelcome = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    _runCts?.Cancel();
                    _runCts = new();
                    CancellationToken runToken = _runCts.Token;
                    TaskCompletionSource<string> welcome = _startWelcome;
                    _receiveLoop = Task.Run(
                        () => RunWithReconnectAsync(welcome, runToken),
                        runToken
                    );
                }
                welcomeTask = _startWelcome.Task;
            }

            // Wait for the first welcome (or cancellation) so the caller gets a usable session id. WaitAsync(ct)
            // registers a single lightweight callback on ct and disposes it the moment EITHER side completes —
            // unlike the previous Task.WhenAny(welcomeTask, Task.Delay(Timeout.Infinite, ct)), whose Delay task
            // (and its ct registration) stayed alive, unobserved, for the lifetime of ct whenever welcomeTask won
            // the race first (the common case: BotLifecycleService and the hosted service both start the bot
            // session on boot, so most callers here win on an already-signaled welcome). No orphaned task or
            // registration survives this call once it returns, for either outcome.
            try
            {
                return Result.Success(await welcomeTask.WaitAsync(ct));
            }
            catch (OperationCanceledException)
            {
                return Result.Failure<string>(
                    "EventSub WebSocket start cancelled before welcome.",
                    "SERVICE_UNAVAILABLE"
                );
            }
        }

        public async Task StopAsync()
        {
            CancellationTokenSource? cts;
            IWebSocketChannel? channel;
            Task? loop;
            lock (_stateLock)
            {
                cts = _runCts;
                channel = _channel;
                loop = _receiveLoop;
                _runCts = null;
                _channel = null;
                _receiveLoop = null;
                // Drop the completed welcome so a later restart re-arms a fresh one instead of returning a dead id.
                _startWelcome = null;
            }

            if (cts is not null)
            {
                await cts.CancelAsync();
                cts.Dispose();
            }

            if (loop is not null)
            {
                try
                {
                    await loop;
                }
                catch (OperationCanceledException) { }
            }

            if (channel is not null)
                await channel.DisposeAsync();

            _sessionId = null;
        }

        private async Task RunWithReconnectAsync(
            TaskCompletionSource<string> firstWelcome,
            CancellationToken ct
        )
        {
            string connectUrl = DefaultWsUrl;
            TimeSpan backoff = TimeSpan.FromSeconds(1);

            while (!ct.IsCancellationRequested)
            {
                string? droppedSessionId = _sessionId;
                string reason;
                try
                {
                    connectUrl = await ConnectAndReceiveAsync(connectUrl, firstWelcome, ct);
                    // A reconnect URL is a handoff: Twitch moves this session's subscriptions to the new
                    // connection, and the welcome there must know which session it replaces.
                    _handoffFromSessionId = connectUrl.Equals(
                        DefaultWsUrl,
                        StringComparison.Ordinal
                    ) switch
                    {
                        true => null,
                        false => _sessionId,
                    };
                    // Until the new welcome lands this session id is dead, so clear it: leaving it set let
                    // every concurrent subscribe POST a session_id Twitch had already retired, answered as
                    // 400 "websocket transport session does not exist or has already disconnected", and then
                    // written back onto the row to poison the next cleanup pass.
                    _sessionId = null;
                    backoff = TimeSpan.FromSeconds(1); // a clean reconnect-url swap resets backoff
                    continue;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (KeepaliveTimeoutException)
                {
                    reason = "keepalive timeout";
                    _logger.LogWarning(
                        "EventSub WS ({Owner}) keepalive timeout; reconnecting in {Backoff:g}",
                        _ownerKey,
                        backoff
                    );
                }
                catch (UnexpectedCloseException close)
                {
                    reason =
                        $"closed by server (code {close.CloseStatus?.ToString() ?? "unknown"} — {close.CloseStatusDescription ?? "none"})";
                    _logger.LogWarning(
                        "EventSub WS ({Owner}) {Reason}; reconnecting in {Backoff:g}",
                        _ownerKey,
                        reason,
                        backoff
                    );
                }
                catch (Exception ex)
                {
                    reason = ex.GetType().Name;
                    _logger.LogWarning(
                        "EventSub WS ({Owner}) dropped ({Reason}: {Detail}); reconnecting in {Backoff:g}",
                        _ownerKey,
                        reason,
                        ex.InnerException?.Message ?? ex.Message,
                        backoff
                    );
                }

                _sessionId = null;
                _handoffFromSessionId = null;
                if (ct.IsCancellationRequested)
                    break;

                if (!await _owner.ShouldReconnectAsync(_ownerKey, ct))
                {
                    await ParkAsync(firstWelcome);
                    break;
                }

                // Exponential backoff capped at 64 s, plus full jitter, so a fleet does not thunder Twitch. The
                // pre-jitter schedule is recorded so a caller (test or diagnostics) can assert the doubling
                // sequence even though the actual delay is randomized.
                lock (_stateLock)
                    _backoffSchedule.Add(backoff);

                await _owner.ForwardDisconnectedAsync(
                    _ownerKey,
                    droppedSessionId,
                    reason,
                    backoff,
                    ct
                );

                try
                {
                    await Task.Delay(WithJitter(backoff), _clock, ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                backoff = TimeSpan.FromSeconds(Math.Min(backoff.TotalSeconds * 2, 64));
                connectUrl = DefaultWsUrl;
            }
        }

        /// <summary>
        /// Ends this session's loop without a reconnect and resets it, so the next
        /// <see cref="EnsureStartedAsync"/> opens a fresh connection instead of returning the dead welcome.
        /// </summary>
        private async Task ParkAsync(TaskCompletionSource<string> firstWelcome)
        {
            IWebSocketChannel? channel;
            lock (_stateLock)
            {
                channel = _channel;
                _channel = null;
                _receiveLoop = null;
                _startWelcome = null;
            }

            firstWelcome.TrySetCanceled();
            if (channel is not null)
                await channel.DisposeAsync();
        }

        /// <summary>Connects, drives the receive loop, and returns the next URL (reconnect-url or default).</summary>
        private async Task<string> ConnectAndReceiveAsync(
            string url,
            TaskCompletionSource<string> firstWelcome,
            CancellationToken ct
        )
        {
            IWebSocketChannel channel = await _channelFactory.ConnectAsync(new(url), ct);

            // Swap atomically and tear down the superseded channel (server-requested reconnect keeps the old
            // socket only until the new one is connected — then it is closed, no leak, no duplicate stream).
            IWebSocketChannel? previous;
            lock (_stateLock)
            {
                previous = _channel;
                _channel = channel;
            }
            if (previous is not null)
                await previous.DisposeAsync();

            if (!url.Equals(DefaultWsUrl, StringComparison.Ordinal))
                _lastReconnectAt = _clock.GetUtcNow();

            byte[] buffer = new byte[64 * 1024];
            StringBuilder frame = new();

            while (!ct.IsCancellationRequested)
            {
                frame.Clear();
                WebSocketReceiveResult result;
                do
                {
                    using CancellationTokenSource keepaliveCts =
                        CancellationTokenSource.CreateLinkedTokenSource(ct);
                    using CancellationTokenSource keepaliveTimer = new(_keepaliveTimeout, _clock);
                    using CancellationTokenRegistration link = keepaliveTimer.Token.Register(
                        static state => ((CancellationTokenSource)state!).Cancel(),
                        keepaliveCts
                    );

                    try
                    {
                        result = await channel.ReceiveAsync(buffer, keepaliveCts.Token);
                    }
                    catch (OperationCanceledException)
                        when (!ct.IsCancellationRequested && keepaliveCts.IsCancellationRequested)
                    {
                        throw new KeepaliveTimeoutException();
                    }

                    // A Close frame here is Twitch (or the network) dropping us unexpectedly — e.g. close code
                    // 4003 "connection unused" (no subscriptions bound in time) or 4004 "reconnect grace time
                    // expired". This is NEVER a clean, planned handoff (that is the "session_reconnect" MESSAGE
                    // handled below, which returns its own reconnect_url) — treating it as one previously let
                    // RunWithReconnectAsync's catch-free return path reset backoff to 1s and immediately
                    // reconnect, tight-spinning against Twitch on a server-side close. Throwing routes it through
                    // the SAME catch(Exception) block as any other drop, so exponential backoff applies here too.
                    if (result.MessageType == WebSocketMessageType.Close)
                        throw new UnexpectedCloseException(
                            result.CloseStatus,
                            result.CloseStatusDescription
                        );

                    frame.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                } while (!result.EndOfMessage);

                string? reconnectUrl = await HandleFrameAsync(frame.ToString(), firstWelcome, ct);
                if (reconnectUrl is not null)
                    return reconnectUrl;
            }

            return DefaultWsUrl;
        }

        /// <summary>Routes one parsed wire frame by its <c>message_type</c>. Returns a reconnect URL when told to swap.</summary>
        private async Task<string?> HandleFrameAsync(
            string json,
            TaskCompletionSource<string> firstWelcome,
            CancellationToken ct
        )
        {
            WireEnvelope? envelope;
            try
            {
                envelope = JsonSerializer.Deserialize<WireEnvelope>(json, WireJson);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "EventSub WS ({Owner}): malformed frame", _ownerKey);
                return null;
            }

            if (envelope?.Metadata is null)
                return null;

            switch (envelope.Metadata.MessageType)
            {
                case "session_welcome":
                {
                    string? sessionId = envelope.Payload?.Session?.Id;
                    if (sessionId is null)
                        break;

                    if (envelope.Payload?.Session?.KeepaliveTimeoutSeconds is { } keepalive and > 0)
                        _keepaliveTimeout = TimeSpan.FromSeconds(keepalive + 5);

                    string? handoffFrom = _handoffFromSessionId;
                    _handoffFromSessionId = null;
                    _sessionId = sessionId;
                    firstWelcome.TrySetResult(sessionId);
                    await _owner.ForwardWelcomeAsync(_ownerKey, sessionId, handoffFrom, ct);
                    break;
                }

                case "session_keepalive":
                    // Liveness only; the receive loop's keepalive timer already tracks silence.
                    break;

                case "session_reconnect":
                {
                    string? reconnectUrl = envelope.Payload?.Session?.ReconnectUrl;
                    _logger.LogInformation(
                        "EventSub WS ({Owner}): server requested reconnect",
                        _ownerKey
                    );
                    return reconnectUrl ?? DefaultWsUrl;
                }

                case "revocation":
                {
                    Wire.Subscription? sub = envelope.Payload?.Subscription;
                    if (sub is not null)
                        await _owner.ForwardRevocationAsync(
                            _ownerKey,
                            sub.Id ?? string.Empty,
                            sub.Type ?? string.Empty,
                            sub.Status ?? "authorization_revoked",
                            ExtractBroadcasterId(envelope.Payload?.Event),
                            ct
                        );
                    break;
                }

                case "notification":
                {
                    Wire.Subscription? sub = envelope.Payload?.Subscription;
                    JsonElement? @event = envelope.Payload?.Event;
                    if (sub?.Type is null || @event is null)
                        break;

                    await _owner.ForwardNotificationAsync(
                        _ownerKey,
                        envelope.Metadata.MessageId ?? Guid.NewGuid().ToString(),
                        ParseTimestamp(envelope.Metadata.MessageTimestamp),
                        sub.Type,
                        sub.Version ?? "1",
                        sub.Id ?? string.Empty,
                        ResolveTenantKey(sub, @event),
                        @event.Value,
                        ct
                    );
                    break;
                }
            }

            return null;
        }

        private TimeSpan WithJitter(TimeSpan baseDelay)
        {
            // Full jitter (AWS recipe): uniform in [0, baseDelay]. Avoids synchronized fleet reconnects.
            double seconds = baseDelay.TotalSeconds * Random.Shared.NextDouble();
            return TimeSpan.FromSeconds(seconds);
        }
    }

    /// <summary>
    /// The Twitch user id this notification belongs to US as.
    ///
    /// <para>For every topic but one, the payload answers it: the event body names the broadcaster whose
    /// channel it happened in. <c>channel.raid</c> is the exception — its payload names the raider AND the
    /// raided, and we subscribe BOTH directions, so the payload cannot say which side we are. Worse, the
    /// payload scan checks <c>to_broadcaster_user_id</c> first, so an outgoing raid would be attributed to
    /// the channel being raided — and if that channel is also hosted here, to a real, wrong tenant.</para>
    ///
    /// <para>The subscription's own condition is the authoritative answer, so raids use it.</para>
    /// </summary>
    private static string ResolveTenantKey(Wire.Subscription sub, JsonElement? @event)
    {
        if (sub is { Type: "channel.raid", Condition: { } condition })
        {
            if (
                condition.TryGetValue("from_broadcaster_user_id", out string? from)
                && !string.IsNullOrEmpty(from)
            )
                return from;
            if (
                condition.TryGetValue("to_broadcaster_user_id", out string? to)
                && !string.IsNullOrEmpty(to)
            )
                return to;
        }

        return ExtractBroadcasterId(@event);
    }

    private static string ExtractBroadcasterId(JsonElement? @event)
    {
        if (@event is not { } element || element.ValueKind != JsonValueKind.Object)
            return string.Empty;

        foreach (string key in BroadcasterIdKeys)
            if (
                element.TryGetProperty(key, out JsonElement value)
                && value.ValueKind == JsonValueKind.String
            )
                return value.GetString() ?? string.Empty;

        return string.Empty;
    }

    // Every channel.*-prefixed topic's event body carries broadcaster_user_id (or, for raids, only
    // to_broadcaster_user_id) — those two keys resolve the tenant for the whole channel-plane surface. The two
    // user-plane topics (user.update, user.whisper.message) carry no broadcaster id at all: user.update's event
    // names the subscribed user as user_id — the broadcaster themselves, so it resolves per channel — and
    // user.whisper.message names the whisper's recipient as to_user_id, the bot's own account. A dedicated bot
    // shared across channels is not a channel, so that id resolves to no tenant; the sink attributes those
    // whispers to the platform sentinel (Guid.Empty) rather than dropping them or guessing a channel.
    private static readonly string[] BroadcasterIdKeys =
    [
        "broadcaster_user_id",
        "to_broadcaster_user_id",
        "user_id",
        "to_user_id",
    ];

    private static DateTimeOffset ParseTimestamp(string? raw) =>
        DateTimeOffset.TryParse(raw, out DateTimeOffset parsed) ? parsed : DateTimeOffset.UtcNow;

    private sealed class KeepaliveTimeoutException : Exception;

    /// <summary>
    /// A server- or network-initiated Close frame (e.g. Twitch close code 4003/4004/4005/4006/4007) — always an
    /// unplanned drop, distinct from the planned "session_reconnect" MESSAGE (which carries its own
    /// reconnect_url and never throws). Routes through the exponential-backoff catch path instead of the
    /// zero-delay "clean URL swap" return.
    /// </summary>
    private sealed class UnexpectedCloseException(
        WebSocketCloseStatus? closeStatus,
        string? closeStatusDescription
    ) : Exception
    {
        public WebSocketCloseStatus? CloseStatus { get; } = closeStatus;
        public string? CloseStatusDescription { get; } = closeStatusDescription;
    }

    // ── Wire frame shapes (System.Text.Json, snake_case Web defaults) ──
    private sealed class WireEnvelope
    {
        public Wire.Metadata? Metadata { get; init; }
        public Wire.Payload? Payload { get; init; }
    }

    private static class Wire
    {
        public sealed class Metadata
        {
            public string? MessageId { get; init; }
            public string? MessageType { get; init; }
            public string? MessageTimestamp { get; init; }
        }

        public sealed class Payload
        {
            public Session? Session { get; init; }
            public Subscription? Subscription { get; init; }
            public JsonElement? Event { get; init; }
        }

        public sealed class Session
        {
            public string? Id { get; init; }
            public string? ReconnectUrl { get; init; }
            public int? KeepaliveTimeoutSeconds { get; init; }
        }

        public sealed class Subscription
        {
            public string? Id { get; init; }
            public string? Type { get; init; }
            public string? Version { get; init; }
            public string? Status { get; init; }

            /// <summary>
            /// The condition Twitch echoes back with every notification. Needed for raids: one
            /// channel.raid payload names BOTH sides, so the payload alone cannot say which of them we
            /// subscribed as — and on an instance hosting both channels, guessing picks the wrong tenant.
            /// </summary>
            public Dictionary<string, string>? Condition { get; init; }
        }
    }
}
