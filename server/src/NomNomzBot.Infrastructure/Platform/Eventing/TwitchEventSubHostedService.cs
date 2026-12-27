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
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Platform;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.DTOs.Twitch.EventSub;
using NomNomzBot.Domain.Enums.Deployment;
using NomNomzBot.Domain.Platform.Entities;
using NomNomzBot.Domain.Platform.Enums;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Twitch.Events;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Platform.Eventing;

/// <summary>
/// The EventSub lifecycle host (twitch-eventsub §3.2/§7): the <c>IHostedService</c> that drives the transport,
/// owns the subscription registry, and turns inbound wire frames into journaled, fanned-out facts via
/// <see cref="INotificationDispatcher"/>. It is the single instance behind <see cref="ITwitchEventSubService"/>
/// and <see cref="IEventSource"/>.
/// <para>
/// It resolves the tenant (Twitch id ⇒ Guid), persists the raw payload, and fans out via
/// <see cref="INotificationDispatcher"/> — which journals the raw event and publishes the strongly-typed
/// per-topic domain event(s) through the §3.7 translator registry. As a singleton it crosses to scoped services
/// (DbContext, resolver, dispatcher) through <see cref="IServiceScopeFactory"/>.
/// </para>
/// </summary>
[RegisteredByHand]
public sealed class TwitchEventSubHostedService
    : ITwitchEventSubService,
        IEventSubNotificationSink,
        IActiveInstanceGate,
        IEventSubHandoverReadiness,
        IHostedService
{
    // How long a refused topic is remembered before one retry: Twitch refusals with unchanged grants do not
    // heal by themselves, but Twitch can open a beta topic or change a rule, so it is not remembered forever.
    private static readonly TimeSpan RefusalBackOff = TimeSpan.FromHours(12);

    // How long the message topic must stay live after a ban before the ban counts as lifted.
    private static readonly TimeSpan BanProbation = TimeSpan.FromMinutes(1);

    private const string BanCheckTopic = "channel.chat.message";

    private const string BannedMessage =
        "The channel banned the bot, so Twitch sends the bot no chat events for it.";

    private const string DisconnectedMessage =
        "The streamer disconnected the bot from their Twitch account; they must sign in again.";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventSubTransport _transport;
    private readonly IEventSubConditionBuilder _conditionBuilder;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _clock;
    private readonly ILogger<TwitchEventSubHostedService> _logger;

    private DateTimeOffset? _lastEventAt;
    private volatile int _activeSubscriptionCount;

    // Per-owner (bot / each broadcaster) enabled-subscription count, refreshed on every RECONNECT welcome
    // (twitch-eventsub §7 hardening) — the previous single process-wide _activeSubscriptionCount could not tell
    // one tenant's healthy re-registration apart from another's silent failure in a multi-tenant deployment.
    private readonly ConcurrentDictionary<string, int> _subscriptionCountByOwner = new();

    // Per-tenant watermark of the last notification actually delivered — the gap-backfill start bound on a
    // reconnect welcome. Guid-keyed (not the process-wide _lastEventAt) so one broadcaster's activity never
    // masks another's gap in a multi-tenant deployment. No entry yet ⇒ nothing to backfill for that tenant
    // (either this is its first-ever connect, or the process just started and hasn't seen it live yet either
    // way, backfilling from "unknown" would mean an unbounded window, which we deliberately never attempt).
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastEventAtByTenant = new();

    // Owners whose session has welcomed at least once this process. The FIRST welcome per owner does NOT trigger
    // a re-register: BotLifecycleService's startup reconcile already subscribes the desired set, so re-registering
    // in parallel just double-POSTs every topic and 409-storms Twitch. Only a RECONNECT welcome (owner already
    // seen) re-homes the rows onto the fresh session.
    private readonly HashSet<string> _welcomedOwners = [];
    private readonly Lock _welcomedLock = new();

    // (broadcaster, event type) -> the grant fingerprint the conduit refused it under. In-process on purpose: a
    // restart forgets it, which costs exactly one retry per topic per boot and needs no column or migration.
    private readonly ConcurrentDictionary<
        (Guid, string),
        (string Fingerprint, DateTimeOffset RefusedAt)
    > _conduitRefusals = new();

    // Post-welcome work runs off the receive loop, chained per owner so one owner's welcomes are handled in
    // arrival order while other owners proceed independently. Each entry is that owner's newest queued run.
    private readonly Dictionary<string, Task> _welcomeWork = [];
    private readonly Lock _welcomeWorkLock = new();
    private readonly CancellationTokenSource _lifetime = new();

    // One gate per (tenant, topic) row, so a topic is never created at Twitch by two callers at once. The map is
    // bounded by the number of registry rows and each gate is a few dozen bytes.
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _subscribeGates = new();

    // Set once the transport has actually been started (after the readiness gate opened), so the dormancy
    // waiter never double-starts and so it stops re-checking once it has handed off to the receive loop.
    private volatile bool _transportStarted;
    private CancellationTokenSource? _dormancyCts;
    private Task? _dormancyWaiter;

    // How often the dormancy waiter re-checks the readiness gate while waiting for onboarding to complete.
    private static readonly TimeSpan ReadinessPollInterval = TimeSpan.FromSeconds(20);

    // How often a STANDBY re-tries the chat-ingest lease during a deploy overlap. The lease probe is one cheap
    // pg_try_advisory_lock, and every second spent waiting here is a second chat is not read after the
    // outgoing colour lets go — so this is short, unlike the onboarding poll above.
    private static readonly TimeSpan StandbyPollInterval = TimeSpan.FromSeconds(2);

    private const string LeadershipResource = "eventsub-chat-ingest";

    // Held by a standby for as long as it waits. The outgoing instance probes it at shutdown: held means a
    // successor is about to take over (blue/green handover), free means nobody is coming (a real outage).
    private const string StandbyResource = "eventsub-chat-ingest-standby";

    private IAsyncDisposable? _standbyClaim;
    private volatile bool _standby;
    private volatile bool _handedOver;
    private readonly TaskCompletionSource _activated = new(
        TaskCreationOptions.RunContinuationsAsynchronously
    );

    // Conduit mode (twitch-eventsub §10): subscriptions live on the deployment's conduit and this instance
    // holds one of its two shards, so a blue/green handover never drops an event. Null coordinator (tests) or
    // no app token (a secret-less self-host) keeps the per-owner WebSocket sessions.
    private readonly IEventSubConduitShardCoordinator? _conduits;
    private volatile bool _conduitMode;

    // How long the outgoing instance waits for its successor's shard to show enabled before it closes its
    // own. The successor claimed its shard at boot, long before the deploy stops us, so this normally ends
    // on the first poll; the bound keeps a broken successor from holding shutdown past docker's stop -t 25.
    private static readonly TimeSpan SuccessorShardWait = TimeSpan.FromSeconds(10);

    /// <summary>How often the active instance re-reads the conduit for shards nobody holds.</summary>
    internal static readonly TimeSpan ShardRecheckInterval = TimeSpan.FromSeconds(60);

    // A conduit refusal is retried after this, even under the same grant set: a moderator who lost the role
    // and got it back has the same grants, so only time can show the refusal is over.
    internal static readonly TimeSpan ConduitRefusalRetry = TimeSpan.FromMinutes(30);

    private Task? _shardRecheckLoop;

    // The shared inbox (twitch-eventsub §10.1): with two instances each holding a shard, the receiver is not
    // necessarily the processor. Every receiver stores here; only the lease holder drains. Null on SQLite,
    // where the single instance processes what it receives directly.
    private readonly IEventSubInbox? _inbox;
    private readonly SemaphoreSlim _inboxSignal = new(0);
    private CancellationTokenSource? _drainCts;
    private Task? _drainLoop;
    private const int InboxBatchSize = 50;

    // Bounds how many inbox notifications this instance dispatches at once (S-CONCURRENCY-DRAIN): a slow
    // command (a long TTS line, a Spotify call) must not hold up every other queued chat message/command
    // behind it, but unlimited parallel dispatch would open unbounded concurrent DB scopes. Sized once at
    // construction from deployment profile + host capability; an explicit Scaling:* config value always wins.
    private readonly SemaphoreSlim _notificationDispatchGate;

    // A notification stays an inbox row until its dispatch ends, so every poll sees it again. This keeps the
    // running ones by inbox id: a poll starts a notification one time only.
    private readonly ConcurrentDictionary<Guid, Task> _inFlightDispatches = new();

    // A standby's notifications reach the active instance only through the database, so the drain also
    // polls; the active instance's own notifications wake it at once through _inboxSignal.
    private static readonly TimeSpan InboxPollInterval = TimeSpan.FromMilliseconds(250);

    private bool UsesInbox => _conduitMode && _inbox is not null;

    // How long an incoming instance may report "not ready" while its shard is unbound. The deploy polls
    // /health/ready for up to 300 s; 60 s is many shard-claim retries yet leaves the deploy most of its
    // budget, and past it the outgoing instance's own bounded successor wait still protects the handover.
    internal static readonly TimeSpan ShardReadyTimeout = TimeSpan.FromSeconds(60);
    private readonly DateTimeOffset _constructedAt;
    private volatile bool _handoverReady;
    private volatile bool _startDecided;

    public bool IsReadyForHandover
    {
        get
        {
            if (_handoverReady)
                return true;

            // Only a STANDBY — an instance that lost the chat-ingest lease to a live holder, which is still
            // serving behind the proxy — may hold readiness back. A lone instance (fresh boot, crash-restart,
            // single-instance self-host, Twitch down at boot) is the only upstream: holding it back would 503
            // the whole port, so it is ready at once whatever its shard is doing. The lease cannot be probed
            // here without taking it, so the standby flag — refreshed on every 2 s lease retry — is the signal.
            if (!_standby)
            {
                // Latch only once StartAsync has decided: a would-be standby must not latch in the moment
                // before it discovers the lease is taken.
                if (_startDecided)
                    _handoverReady = true;
                return true;
            }

            bool ready =
                !_conduitMode
                || _conduits?.ClaimedShardId is not null
                || _clock.GetUtcNow() - _constructedAt >= ShardReadyTimeout;
            if (ready)
                _handoverReady = true;
            return ready;
        }
    }

    public TwitchEventSubHostedService(
        IServiceScopeFactory scopeFactory,
        IEventSubTransport transport,
        IEventSubConditionBuilder conditionBuilder,
        IEventBus eventBus,
        TimeProvider clock,
        ILogger<TwitchEventSubHostedService> logger,
        IEventSubConduitShardCoordinator? conduits = null,
        IEventSubInbox? inbox = null,
        IDeploymentProfileService? deploymentProfile = null,
        IOptions<ScalingOptions>? scalingOptions = null
    )
    {
        _inbox = inbox;
        _constructedAt = clock.GetUtcNow();
        _scopeFactory = scopeFactory;
        _transport = transport;
        _conditionBuilder = conditionBuilder;
        _eventBus = eventBus;
        _clock = clock;
        _logger = logger;
        _conduits = conduits;
        _notificationDispatchGate = new SemaphoreSlim(
            ResolveNotificationDispatchConcurrency(
                deploymentProfile,
                scalingOptions?.Value ?? new()
            )
        );

        if (_transport is WebSocketEventSubTransport ws)
            ws.BindSink(this);
    }

    /// <summary>
    /// SaaS scales with the shared Postgres + Redis tier's real headroom; self-host derives its bound from
    /// the host's own hardware and database engine, four notifications deep per allowed concurrent pipeline
    /// (a notification spends most of its time waiting on I/O — TTS synthesis, a Helix call — not CPU, so a
    /// wider dispatch bound than the per-channel pipeline cap is safe and keeps unrelated channels from
    /// queueing behind each other).
    /// </summary>
    private static int ResolveNotificationDispatchConcurrency(
        IDeploymentProfileService? deploymentProfile,
        ScalingOptions options
    )
    {
        DeploymentProfileSnapshot? profile = TryReadDeploymentProfile(deploymentProfile);
        if (profile is { Mode: DeploymentMode.Saas })
            return Math.Max(1, options.SaasMaxConcurrentNotificationDispatch);

        if (options.SelfHostMaxConcurrentNotificationDispatch is { } overridden)
            return Math.Max(1, overridden);

        int perChannel = ScalingDefaults.ResolveSelfHostMaxConcurrentPerChannel(
            profile?.DbProvider,
            options.SelfHostMaxConcurrentPerChannel
        );
        return Math.Max(1, perChannel * 4);
    }

    private static DeploymentProfileSnapshot? TryReadDeploymentProfile(
        IDeploymentProfileService? deploymentProfile
    )
    {
        if (deploymentProfile is null)
            return null;

        try
        {
            return deploymentProfile.Current;
        }
        catch (InvalidOperationException)
        {
            // Read before DetectAndPersistAsync resolved it — this runs at construction time, before boot
            // has necessarily finished. Fall back to the conservative self-host-lite default.
            return null;
        }
    }

    public string Provider => "twitch";

    // ── IHostedService ──────────────────────────────────────────────────────

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Dormant until onboarding: a fresh, un-onboarded self-host has no platform bot token, so connecting
        // the EventSub transport would only reconnect-loop against Twitch (no subscriptions to keep it alive).
        // Stay quiet until a bot account is authorized — the waiter re-checks the gate and starts it then, so an
        // onboarding completed at runtime activates EventSub without a process restart. The full/SaaS path has a
        // configured bot, so the gate is already open and the transport starts immediately on this first check.
        if (!await IsPlatformBotConfiguredAsync(cancellationToken))
        {
            _logger.LogInformation("EventSub: waiting for onboarding before connecting to Twitch.");
            // Capture the token into a LOCAL before handing it to the lambda: the lambda may start on the
            // thread pool after StopAsync has already disposed + nulled the field, and reading the field
            // there is a null/disposed race (the CI-flaking NRE in the dormancy tests).
            CancellationTokenSource dormancyCts = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken
            );
            CancellationToken dormancyToken = dormancyCts.Token;
            _dormancyCts = dormancyCts;
            _dormancyWaiter = Task.Run(
                () => WaitForReadinessThenStartAsync(ReadinessPollInterval, dormancyToken),
                dormancyToken
            );
            // Not a standby: nothing else owns the bot, the bot just is not onboarded yet.
            _activated.TrySetResult();
            _startDecided = true;
            return;
        }

        await EnterConduitModeAsync(cancellationToken);

        // A configured instance still may not simply connect: during a switchover BOTH colours are
        // configured, so whoever loses the lease has to wait rather than open a second chat session. Losing
        // it is not a fault — it re-checks on a short standby poll.
        _leadership = await TryAcquireAsync(LeadershipResource, cancellationToken);
        if (_leadership is null)
        {
            _logger.LogInformation(
                "EventSub: another instance holds chat ingest (deploy overlap) — waiting for handover."
            );
            _standby = true;
            _startDecided = true;
            _standbyClaim = await TryAcquireAsync(StandbyResource, cancellationToken);
            await OpenStandbyShardAsync(cancellationToken);
            CancellationTokenSource waitCts = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken
            );
            CancellationToken waitToken = waitCts.Token;
            _dormancyCts = waitCts;
            _dormancyWaiter = Task.Run(
                () => WaitForReadinessThenStartAsync(StandbyPollInterval, waitToken),
                waitToken
            );
            return;
        }

        _startDecided = true;
        _activated.TrySetResult();
        await StartTransportAsync(cancellationToken);
        if (_transportStarted)
            return;

        // The lease is ours but the transport did not start: keep retrying rather than stay silently deaf.
        CancellationTokenSource retryCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken
        );
        CancellationToken retryToken = retryCts.Token;
        _dormancyCts = retryCts;
        _dormancyWaiter = Task.Run(
            () => WaitForReadinessThenStartAsync(StandbyPollInterval, retryToken),
            retryToken
        );
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // From here on this instance is no longer the active one: single-instance workers (the music
        // hand-over poller) stop acting, so they never overlap with the successor that is about to take over.
        _handedOver = true;

        // Takeover order (twitch-eventsub §10.1): stop processing FIRST — the notification in hand finishes,
        // everything still waiting stays in the inbox — and only after our sockets close is the lease
        // released, which is the moment the successor starts draining. Never both, never neither.
        await StopInboxDrainAsync();

        await _lifetime.CancelAsync();
        if (_shardRecheckLoop is not null)
            await _shardRecheckLoop;

        // Cancel first, dispose only AFTER the waiter has been awaited — the waiter's PeriodicTimer
        // registers on the token, and registering against a disposed source throws.
        if (_dormancyCts is not null)
            await _dormancyCts.CancelAsync();

        if (_dormancyWaiter is not null)
        {
            try
            {
                await _dormancyWaiter;
            }
            catch (OperationCanceledException) { }
            _dormancyWaiter = null;
        }

        if (_dormancyCts is not null)
        {
            _dormancyCts.Dispose();
            _dormancyCts = null;
        }

        // Runs AFTER the drain window (ApplicationStopping → /health/ready fails → proxy stops routing →
        // HostOptions.ShutdownTimeout drain → normal StopAsync sequence), so the transport keeps consuming
        // EventSub notifications while this instance drains. Exception-safe: a transport fault here must
        // never abort the rest of host teardown (Z4).
        await AwaitSuccessorShardAsync(cancellationToken);
        try
        {
            await _transport.StopAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "EventSub transport failed to stop cleanly during shutdown.");
        }
        _conduits?.ReleaseClaim();

        // Release chat ingest only AFTER our sockets are closed, so the successor (polling every
        // StandbyPollInterval) never has both instances reading the same chat, and it never has to wait out
        // a lease TTL either — the advisory lock frees the instant it is released.
        await ReleaseLeasesAsync();

        await WhenWelcomeWorkIdleAsync();
    }

    /// <summary>
    /// The zero-downtime half of the handover (twitch-eventsub §10): when a successor is waiting, do not close
    /// our shard's session until Twitch shows the successor's shard enabled. From then on a notification routed
    /// to our (now disabled) shard is resent to the successor's, so closing loses nothing. A lone instance has
    /// no successor and closes at once — that stop is a real outage, and it is announced as one.
    /// </summary>
    private async Task AwaitSuccessorShardAsync(CancellationToken ct)
    {
        if (!_conduitMode || _conduits?.ClaimedShardId is null)
            return;

        try
        {
            if (!await HasWaitingSuccessorAsync(ct))
                return;

            bool successorLive = await _conduits.WaitForSuccessorShardAsync(SuccessorShardWait, ct);
            _logger.LogInformation(
                successorLive switch
                {
                    true => "EventSub: successor shard is live — handing over without a gap.",
                    false => "EventSub: successor shard did not come up; closing our shard anyway.",
                }
            );
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "EventSub: successor shard check failed; closing our shard.");
        }
        catch (OperationCanceledException)
        {
            // Shutdown budget ran out; closing now is all that is left.
        }
    }

    /// <summary>
    /// Decides conduit mode once per process: on when the conduit coordinator is present and Twitch hands this
    /// app its conduit (an app access token exists). Otherwise the per-owner WebSocket sessions stay in charge.
    /// </summary>
    private async Task EnterConduitModeAsync(CancellationToken ct)
    {
        if (_conduitProbed || _conduits is null)
            return;
        _conduitProbed = true;

        Result<string> conduit = await _conduits.EnsureConduitAsync(ct);
        if (conduit.IsFailure)
        {
            _logger.LogWarning(
                "EventSub: conduit unavailable ({Error}) — using per-owner WebSocket sessions; deploys keep a short handover gap.",
                conduit.ErrorMessage
            );
            return;
        }

        _conduitMode = true;
        _logger.LogInformation("EventSub: conduit mode on (conduit {ConduitId}).", conduit.Value);
        CancellationToken lifetime = _lifetime.Token;
        // Not lifetime: a stop before the loop starts would cancel the Task itself, and StopAsync would throw.
        // The loop ends on the token by itself.
        _shardRecheckLoop = Task.Run(
            () => RecheckShardsPeriodicallyAsync(lifetime),
            CancellationToken.None
        );
    }

    /// <summary>
    /// Adopts every conduit shard nobody holds onto our shard's session, so Twitch drops nothing routed to a
    /// shard a departed instance left behind. Only the active instance does this: a standby is not the one
    /// that stays, and a draining (handed-over) instance would pull shards onto a session about to close.
    /// </summary>
    internal async Task RecheckConduitShardsAsync(CancellationToken ct)
    {
        if (!_conduitMode || _conduits is null || !IsActiveInstance)
            return;

        Result<IReadOnlyList<string>> adopted = await _conduits.AdoptOrphanedShardsAsync(ct);
        if (adopted.IsFailure)
            _logger.LogWarning(
                "EventSub: conduit shard re-check failed: {Error}",
                adopted.ErrorMessage
            );
    }

    /// <summary>
    /// The safety net behind the claim-time and takeover adoption: Twitch can mark a shard disconnected at
    /// any moment (a departed colour's socket closing late), and the database row stays "enabled" regardless.
    /// </summary>
    private async Task RecheckShardsPeriodicallyAsync(CancellationToken ct)
    {
        try
        {
            using PeriodicTimer timer = new(ShardRecheckInterval, _clock);
            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    await RecheckConduitShardsAsync(ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogError(
                        ex,
                        "EventSub: conduit shard re-check failed; retrying next tick"
                    );
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Host is stopping.
        }
    }

    private volatile bool _conduitProbed;

    /// <summary>
    /// A standby in conduit mode opens its shard session straight away: it then receives its half of the
    /// notifications from the moment it is up, and the outgoing instance can hand over without a gap.
    /// </summary>
    private async Task OpenStandbyShardAsync(CancellationToken ct)
    {
        if (!_conduitMode)
            return;

        Result<EventSubTransportHandle> opened = await _transport.EnsureSessionAsync(
            EventSubOwnerKeys.ConduitShard,
            ct
        );
        if (opened.IsFailure)
            _logger.LogWarning(
                "EventSub: standby could not open its conduit shard session: {Error}",
                opened.ErrorMessage
            );
    }

    private async Task ReleaseLeasesAsync()
    {
        if (_leadership is not null)
        {
            await _leadership.DisposeAsync();
            _leadership = null;
        }

        if (_standbyClaim is not null)
        {
            await _standbyClaim.DisposeAsync();
            _standbyClaim = null;
        }
    }

    // ── IActiveInstanceGate ─────────────────────────────────────────────────

    // Not active until StartAsync has decided: before that this instance may well be a standby.
    public bool IsActiveInstance => _startDecided && !_standby && !_handedOver;

    /// <summary>
    /// The one gate for every path that opens an owner session, creates or deletes a subscription (re-auth
    /// recovery, onboarding seed, reconcile, scope handlers, dashboard resubscribe, BotLifecycleService sync —
    /// they all go through this service). Closed until StartAsync has decided whether this instance holds the
    /// lease: in production a token-refresh recovery ran in that window on the INCOMING colour and deleted
    /// the live colour's subscriptions. Closed for a standby and after hand-over.
    /// </summary>
    private bool MayOwnSubscriptions => IsActiveInstance;

    /// <summary>
    /// Test seam: declares this instance the decided lease holder without running StartAsync, for tests that
    /// drive the subscription registry directly. Production decides only in StartAsync.
    /// </summary>
    internal void AssumeLeaseHolderForTests() => _startDecided = true;

    public Task WaitUntilActiveAsync(CancellationToken ct) => _activated.Task.WaitAsync(ct);

    public async Task<bool> HasWaitingSuccessorAsync(CancellationToken ct)
    {
        // A standby holds the standby claim for as long as it waits, so failing to take it means someone is
        // queued behind us. Taking it means nobody is — give it straight back.
        IAsyncDisposable? probe = await TryAcquireAsync(StandbyResource, ct);
        if (probe is null)
            return true;

        await probe.DisposeAsync();
        return false;
    }

    /// <summary>
    /// Starts the transport and records the handle. Idempotent against the dormancy waiter via
    /// <see cref="_transportStarted"/>, so onboarding completing exactly as the host stops cannot double-start.
    /// </summary>
    private async Task StartTransportAsync(CancellationToken ct)
    {
        if (_transportStarted)
            return;

        // Only the lease holder gets here, so this is the one instance that processes the inbox.
        StartInboxDrain();

        // In conduit mode the shard session IS the transport: every conduit subscription's notifications
        // arrive on it, so the bot's own session is only opened later if a topic falls back to it.
        Result<EventSubTransportHandle> started = _conduitMode switch
        {
            true => await _transport.EnsureSessionAsync(EventSubOwnerKeys.ConduitShard, ct),
            false => await _transport.StartAsync(ct),
        };
        if (started.IsFailure)
        {
            _logger.LogWarning("EventSub transport failed to start: {Error}", started.ErrorMessage);
            return;
        }

        _transportStarted = true;
        _logger.LogInformation("EventSub transport started ({Kind})", _transport.Kind);
    }

    /// <summary>
    /// While dormant, re-checks the readiness gate every <see cref="ReadinessPollInterval"/> and starts the
    /// transport the first time the platform bot is configured (onboarding completed). No per-tick logging — the
    /// single "waiting" line was logged once at startup; the next line is the steady-state "transport started".
    /// </summary>
    private async Task WaitForReadinessThenStartAsync(TimeSpan pollInterval, CancellationToken ct)
    {
        try
        {
            using PeriodicTimer timer = new(pollInterval);
            while (await timer.WaitForNextTickAsync(ct))
            {
                // A failed tick must never end the waiter: a standby whose waiter died stays standby forever,
                // and the bot goes deaf the moment the old colour stops.
                try
                {
                    if (await AdvanceTowardRunningAsync(ct))
                        return;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogError(ex, "EventSub: handover check failed; retrying next tick");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Host is shutting down before onboarding completed — end the waiter quietly.
        }
    }

    /// <summary>
    /// One waiter tick: take the chat-ingest lease if this instance does not hold it yet, then start the
    /// transport. True once the transport runs; a failed start is retried on the next tick.
    /// </summary>
    private async Task<bool> AdvanceTowardRunningAsync(CancellationToken ct)
    {
        if (_leadership is null)
        {
            if (!await IsPlatformBotConfiguredAsync(ct))
                return false;

            await EnterConduitModeAsync(ct);

            // ONE instance reads chat. A blue/green switchover deliberately runs both colours at once
            // (the new one must pass /health/ready before the old is drained), which is harmless for
            // HTTP because Caddy picks one — but EventSub is not request-scoped: a second instance
            // opens its own sessions, receives the same channel.chat.message, and answers every command
            // a second time. That is the "two bots" the owner saw, on every deploy. TimerService already
            // takes this same lease for the same reason; the chat ingest path never did.
            _leadership = await TryAcquireAsync(LeadershipResource, ct);
            if (_leadership is null)
            {
                _standby = true;
                _standbyClaim ??= await TryAcquireAsync(StandbyResource, ct);
                await OpenStandbyShardAsync(ct);
                return false;
            }

            // Took over: stop advertising as a waiting successor, then open the chat sessions.
            if (_standbyClaim is not null)
            {
                await _standbyClaim.DisposeAsync();
                _standbyClaim = null;
            }
            _standby = false;
            _activated.TrySetResult();
            _logger.LogInformation("EventSub: took over chat ingest");
        }

        await StartTransportAsync(ct);
        // The outgoing colour's shard is left behind the moment it releases the lease: adopt it now rather
        // than on the next periodic re-check.
        if (_transportStarted)
            await RecheckConduitShardsAsync(ct);
        return _transportStarted;
    }

    /// <summary>
    /// The chat-ingest leadership lease. Held for as long as this instance owns EventSub and released on
    /// shutdown, so the OUTGOING colour hands over cleanly: the incoming one keeps polling here and starts
    /// only once the lease is genuinely free, instead of both talking at once.
    /// </summary>
    private IAsyncDisposable? _leadership;

    private async Task<IAsyncDisposable?> TryAcquireAsync(string resource, CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IRunOnceGuard guard = scope.ServiceProvider.GetRequiredService<IRunOnceGuard>();
        return await guard.TryAcquireAsync(resource, LeadershipTtl, ct);
    }

    /// <summary>
    /// A standby must not open Twitch sessions or create subscriptions: that is exactly the second chat
    /// session the lease exists to prevent, and its creates would 409 against the live instance's topics and
    /// sit "pending" until a later reconcile. The active instance's takeover sync subscribes everything.
    /// </summary>
    private static Result<T> StandbyRefusal<T>() =>
        Result.Failure<T>(StandbyMessage, "SERVICE_UNAVAILABLE");

    private const string StandbyMessage =
        "This instance is a standby during a deploy overlap; the active instance owns EventSub.";

    /// <summary>Nominal only: the Postgres guard backs this with an advisory lock on its OWN connection, so
    /// the hold lasts as long as the process and a hard kill releases it automatically — there is no window
    /// where a dead instance keeps chat hostage.</summary>
    private static readonly TimeSpan LeadershipTtl = TimeSpan.FromMinutes(2);

    private async Task<bool> IsPlatformBotConfiguredAsync(CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IPlatformBotReadinessGate gate =
            scope.ServiceProvider.GetRequiredService<IPlatformBotReadinessGate>();
        return await gate.IsPlatformBotConfiguredAsync(ct);
    }

    // ── IEventSubNotificationSink (called by the transport receive loop) ────

    public Task OnSessionWelcomeAsync(
        string sessionId,
        string ownerKey,
        string? handoffFromSessionId,
        CancellationToken ct
    )
    {
        _logger.LogInformation(
            "EventSub session welcome ({Owner} / {SessionId}, handoff from {HandoffFrom})",
            ownerKey,
            sessionId,
            handoffFromSessionId ?? "none"
        );

        // Queued, never awaited here: this runs on the receive loop, and cleanup + re-register + backfill can
        // take far longer than the 10 s Twitch allows between a welcome and the first subscription. While it
        // ran inline no frame was read, so the first create landed late and Twitch closed the session (4003).
        lock (_welcomeWorkLock)
        {
            Task previous = _welcomeWork.GetValueOrDefault(ownerKey) ?? Task.CompletedTask;
            _welcomeWork[ownerKey] = Task.Run(
                () => RunWelcomeWorkAsync(previous, sessionId, ownerKey, handoffFromSessionId, ct),
                CancellationToken.None
            );
        }

        return Task.CompletedTask;
    }

    /// <summary>Completes once every queued post-welcome run has finished (shutdown drain + test seam).</summary>
    internal async Task WhenWelcomeWorkIdleAsync()
    {
        while (true)
        {
            Task[] pending;
            lock (_welcomeWorkLock)
                pending = [.. _welcomeWork.Values.Where(t => !t.IsCompleted)];
            if (pending.Length == 0)
                return;
            await Task.WhenAll(pending);
        }
    }

    private async Task RunWelcomeWorkAsync(
        Task previous,
        string sessionId,
        string ownerKey,
        string? handoffFromSessionId,
        CancellationToken sessionToken
    )
    {
        // Never faults: every run catches its own failure below, so one bad welcome cannot block the next.
        await previous;
        if (sessionToken.IsCancellationRequested || _lifetime.IsCancellationRequested)
            return;

        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(
            sessionToken,
            _lifetime.Token
        );
        try
        {
            if (ownerKey == EventSubOwnerKeys.ConduitShard)
                await HandleShardWelcomeAsync(sessionId, linked.Token);
            else if (handoffFromSessionId is null)
                await HandleFreshWelcomeAsync(sessionId, ownerKey, linked.Token);
            else
                await HandleHandoffWelcomeAsync(
                    sessionId,
                    ownerKey,
                    handoffFromSessionId,
                    linked.Token
                );
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // The session or the host stopped; the next welcome re-runs this work.
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "EventSub post-welcome work failed for owner {Owner} ({SessionId})",
                ownerKey,
                sessionId
            );
        }
    }

    /// <summary>
    /// Binds a shard to the shard session's welcome — fresh or after a <c>session_reconnect</c>. Twitch closes a
    /// session no shard claims within 10 s of its welcome, so this runs first and alone; if every shard is taken
    /// the close that follows re-dials with backoff and this retries on the next welcome.
    /// </summary>
    private async Task HandleShardWelcomeAsync(string sessionId, CancellationToken ct)
    {
        if (_conduits is null)
            return;

        Result<string> claimed = await _conduits.ClaimShardAsync(sessionId, ct);
        if (claimed.IsFailure)
        {
            _logger.LogWarning(
                "EventSub: no conduit shard for session {SessionId}: {Error}",
                sessionId,
                claimed.ErrorMessage
            );
            return;
        }

        await RecheckConduitShardsAsync(ct);
    }

    private async Task HandleFreshWelcomeAsync(
        string sessionId,
        string ownerKey,
        CancellationToken ct
    )
    {
        // Deleting "stale" subscriptions and re-registering is the live instance's job; a standby (or an
        // instance not yet sure it is not one) would delete the live instance's subscriptions.
        if (!MayOwnSubscriptions)
            return;

        // A fresh welcome for this OWNER means its previous WebSocket session is dead. Twitch keeps that session's
        // subscriptions in a `websocket_disconnected` state for ~1 minute, and a re-create's 409-conflict key
        // is (type + condition) — session-independent — so those lingering subs would 409 every re-create and
        // strand this owner's topics. Clear this owner's dead-session orphans first (never another owner's).
        await CleanupOwnerStaleSubsAsync(ownerKey, sessionId, ct);

        // Re-register the owner's rows onto the fresh session ONLY on a RECONNECT welcome. The FIRST welcome per
        // owner is skipped: BotLifecycleService's startup reconcile subscribes the desired set, so re-registering
        // here too just double-POSTs every topic and 409-storms Twitch.
        bool firstWelcome;
        lock (_welcomedLock)
            firstWelcome = _welcomedOwners.Add(ownerKey);

        int ownerSubscriptionCount = _subscriptionCountByOwner.GetValueOrDefault(ownerKey);
        if (!firstWelcome)
        {
            ownerSubscriptionCount = await ReRegisterOwnerAsync(ownerKey, ct);
            _subscriptionCountByOwner[ownerKey] = ownerSubscriptionCount;
            _activeSubscriptionCount = _subscriptionCountByOwner.Values.Sum();
            await BackfillOwnerGapAsync(ownerKey, ct);
        }

        await PublishConnectedAsync(ownerKey, sessionId, ownerSubscriptionCount, ct);
    }

    /// <summary>
    /// A <c>session_reconnect</c> handoff: Twitch migrated the old session's subscriptions onto this one, so
    /// nothing is deleted or re-created — the registry rows only follow the session id. Events kept flowing on
    /// the old connection until this welcome, so there is no gap to backfill either.
    /// </summary>
    private async Task HandleHandoffWelcomeAsync(
        string sessionId,
        string ownerKey,
        string handoffFromSessionId,
        CancellationToken ct
    )
    {
        await RehomeHandedOffSubsAsync(ownerKey, handoffFromSessionId, sessionId, ct);
        lock (_welcomedLock)
            _welcomedOwners.Add(ownerKey);

        await PublishConnectedAsync(
            ownerKey,
            sessionId,
            _subscriptionCountByOwner.GetValueOrDefault(ownerKey),
            ct
        );
    }

    private async Task PublishConnectedAsync(
        string ownerKey,
        string sessionId,
        int ownerSubscriptionCount,
        CancellationToken ct
    )
    {
        // A broadcaster-owned session's key IS the tenant Guid (EventSubOwnerKeys.For) — surface it on the
        // event so a per-broadcaster consumer can act on it (a welcome needs no user token, so it is never
        // read as proof the broadcaster's grant is alive); the shared
        // bot session carries no single tenant, so it stays the platform sentinel.
        Guid connectedBroadcasterId = Guid.TryParse(ownerKey, out Guid parsedOwner) switch
        {
            true => parsedOwner,
            false => Guid.Empty,
        };

        await _eventBus.PublishAsync(
            new EventSubConnectedEvent
            {
                BroadcasterId = connectedBroadcasterId,
                Transport = _transport.Kind,
                SessionId = sessionId,
                ActiveSubscriptionCount = ownerSubscriptionCount,
                OccurredAt = _clock.GetUtcNow(),
            },
            ct
        );
    }

    public async Task<bool> ShouldReconnectAsync(string ownerKey, CancellationToken ct)
    {
        // The shard session carries every conduit subscription; it always comes back.
        if (ownerKey == EventSubOwnerKeys.ConduitShard)
            return true;

        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        if (await IsDisconnectedOwnerAsync(db, ownerKey, ct))
        {
            ParkOwner(ownerKey);
            _logger.LogInformation(
                "EventSub: {Owner} disconnected the bot — session closed, no reconnect until the streamer signs in again",
                ownerKey
            );
            return false;
        }

        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.Where(s => s.Enabled && s.DeletedAt == null)
            .ToListAsync(ct);
        List<EventSubSubscription> owned = [.. rows.Where(r => OwnerKeyFor(r) == ownerKey)];

        // In conduit mode an owner session only carries the topics that fell back from the conduit. With
        // none left it would sit empty and Twitch would close it every 10 s — so it stays closed.
        if (_conduitMode)
        {
            owned = [.. owned.Where(r => r.ConduitId is null)];
            if (owned.Count == 0)
                return false;
        }

        if (owned.Count == 0)
            return true;

        foreach (EventSubSubscription row in owned)
        {
            EventSubTokenOwnerKind tokenOwner = TokenOwnerFor(
                row.BroadcasterId,
                row.EventType,
                row.Condition
            );
            if (
                await GrantGateHoldAsync(db, row, tokenOwner, ct) is null
                && !await LacksBroadcasterTokenAsync(db, row.BroadcasterId, tokenOwner, ct)
            )
                return true;
        }

        ParkOwner(ownerKey);
        _logger.LogWarning(
            "EventSub: all {Count} topic(s) for owner {Owner} are refused until its grant changes — session closed, no reconnect until then",
            owned.Count,
            ownerKey
        );
        return false;
    }

    // The next welcome of a parked owner comes from a subscribe that passed the grant gate, and that caller
    // registers its topics itself — treating the welcome as a reconnect would double-POST them.
    private void ParkOwner(string ownerKey)
    {
        lock (_welcomedLock)
            _welcomedOwners.Remove(ownerKey);
        _subscriptionCountByOwner[ownerKey] = 0;
        _activeSubscriptionCount = _subscriptionCountByOwner.Values.Sum();
    }

    // Only a broadcaster's own session can lose its sign-in this way; the bot's key is not a channel id.
    private static async Task<bool> IsDisconnectedOwnerAsync(
        IApplicationDbContext db,
        string ownerKey,
        CancellationToken ct
    ) =>
        Guid.TryParse(ownerKey, out Guid broadcasterId)
        && await BotChannelAccessRules.IsDisconnectedAsync(db, broadcasterId, ct);

    public async Task OnNotificationAsync(
        string messageId,
        DateTimeOffset messageTimestamp,
        string subscriptionType,
        string subscriptionVersion,
        string subscriptionId,
        string twitchBroadcasterUserId,
        JsonElement @event,
        CancellationToken ct
    )
    {
        if (!UsesInbox)
        {
            await ProcessNotificationAsync(
                messageId,
                messageTimestamp,
                subscriptionType,
                subscriptionVersion,
                subscriptionId,
                twitchBroadcasterUserId,
                @event,
                ct
            );
            return;
        }

        // Receiving is not processing: store it, and let whichever instance holds the lease dispatch it.
        _lastEventAt = _clock.GetUtcNow();
        await _inbox!.EnqueueAsync(
            new EventSubInboxMessage
            {
                MessageId = messageId,
                MessageTimestamp = messageTimestamp.UtcDateTime,
                SubscriptionType = subscriptionType,
                SubscriptionVersion = subscriptionVersion,
                SubscriptionId = subscriptionId,
                TwitchBroadcasterUserId = twitchBroadcasterUserId,
                EventJson = @event.GetRawText(),
                ReceivedAt = _clock.GetUtcNow().UtcDateTime,
            },
            CancellationToken.None
        );
        _inboxSignal.Release();
    }

    // ── Inbox drain (twitch-eventsub §10.1) ─────────────────────────────────

    /// <summary>
    /// Starts draining the inbox. Called only once this instance holds the chat-ingest lease, so exactly one
    /// instance drains at any time.
    /// </summary>
    private void StartInboxDrain()
    {
        if (!UsesInbox || _drainLoop is not null)
            return;

        _drainCts = new();
        CancellationToken token = _drainCts.Token;
        _drainLoop = Task.Run(() => DrainInboxAsync(token), CancellationToken.None);
    }

    /// <summary>
    /// Stops the drain and waits for the notification in hand to finish dispatching. Runs BEFORE the lease is
    /// released: whatever is still waiting stays in the inbox for the successor, nothing is dispatched twice.
    /// </summary>
    private async Task StopInboxDrainAsync()
    {
        if (_drainCts is null || _drainLoop is null)
            return;

        await _drainCts.CancelAsync();
        await _drainLoop;
        _drainCts.Dispose();
        _drainCts = null;
        _drainLoop = null;
    }

    private async Task DrainInboxAsync(CancellationToken stop)
    {
        try
        {
            await PollInboxUntilStoppedAsync(stop);
        }
        finally
        {
            // Nothing is left half-processed when the lease is released (StopInboxDrainAsync relies on that).
            await Task.WhenAll(_inFlightDispatches.Values);
        }
    }

    private async Task PollInboxUntilStoppedAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await DrainBatchAsync(stop);
                await _inboxSignal.WaitAsync(InboxPollInterval, stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // The database blinked; the rows are still there. Retry after a pause, never drop them.
                _logger.LogWarning(ex, "EventSub inbox drain failed; retrying.");
                try
                {
                    await Task.Delay(InboxPollInterval, _clock, stop);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    /// Starts every waiting notification, bounded but CONCURRENT (S-CONCURRENCY-DRAIN), and returns without
    /// waiting for them: a slow chat command (an 88-second raid wait, a long TTS line) must not hold up a
    /// notification that arrives after it. The stop token is honoured between notifications.
    /// </summary>
    internal async Task DrainBatchAsync(CancellationToken stop)
    {
        // A failed dispatch keeps its row for a retry. The retry belongs to the next poll: a restart inside
        // this one would spin on a failure that lasts.
        HashSet<Guid> startedThisPoll = [];
        try
        {
            while (!stop.IsCancellationRequested)
            {
                IReadOnlyList<EventSubInboxMessage> batch = await _inbox!.PeekAsync(
                    InboxBatchSize,
                    CancellationToken.None
                );
                if (batch.Count == 0)
                    break;

                bool startedAny = false;
                foreach (EventSubInboxMessage message in batch)
                {
                    if (stop.IsCancellationRequested)
                        break;

                    if (_inFlightDispatches.ContainsKey(message.Id))
                        continue;

                    if (!startedThisPoll.Add(message.Id))
                        continue;

                    startedAny = true;
                    // Honours stop while waiting for a free slot too — a shutdown must never start a NEW
                    // dispatch, only finish ones already in flight (the drain loop awaits those when it ends).
                    await _notificationDispatchGate.WaitAsync(stop);
                    Guid id = message.Id;
                    Task dispatch = DispatchOneAsync(message);
                    _inFlightDispatches[id] = dispatch;
                    _ = dispatch.ContinueWith(
                        finished => _inFlightDispatches.TryRemove(id, out _),
                        TaskScheduler.Default
                    );
                }

                // Every peeked message is already running (none new) — re-peeking immediately would just
                // spin on the same not-yet-removed rows. Let the outer poll cadence back off instead.
                if (!startedAny)
                    break;
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Stopped while waiting for a dispatch slot — the drain loop awaits what is already running.
        }
    }

    /// <summary>Processes and removes one inbox message on its own task, releasing the dispatch gate (and
    /// logging) whatever the outcome — a fault here must never leave the gate permanently down a slot.</summary>
    private async Task DispatchOneAsync(EventSubInboxMessage message)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(message.EventJson);
            await ProcessNotificationAsync(
                message.MessageId,
                new DateTimeOffset(
                    DateTime.SpecifyKind(message.MessageTimestamp, DateTimeKind.Utc)
                ),
                message.SubscriptionType,
                message.SubscriptionVersion,
                message.SubscriptionId,
                message.TwitchBroadcasterUserId,
                document.RootElement.Clone(),
                CancellationToken.None
            );
            await _inbox!.RemoveAsync(message.Id, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "EventSub notification dispatch failed for message {MessageId}",
                message.MessageId
            );
        }
        finally
        {
            _notificationDispatchGate.Release();
        }
    }

    /// <summary>Resolves the tenant, then journals and fans the notification out through the dispatcher.</summary>
    private async Task ProcessNotificationAsync(
        string messageId,
        DateTimeOffset messageTimestamp,
        string subscriptionType,
        string subscriptionVersion,
        string subscriptionId,
        string twitchBroadcasterUserId,
        JsonElement @event,
        CancellationToken ct
    )
    {
        _lastEventAt = _clock.GetUtcNow();

        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        ITwitchIdentityResolver resolver =
            scope.ServiceProvider.GetRequiredService<ITwitchIdentityResolver>();

        Guid? tenant = await resolver.GetBroadcasterIdAsync(twitchBroadcasterUserId, ct);
        if (tenant is null || tenant == Guid.Empty)
        {
            // user.whisper.message is a PLATFORM-plane fact: its wire id is the recipient (to_user_id) —
            // the bot's own account, which is not a channel when a dedicated bot is configured. Attribute it
            // to the platform sentinel (Guid.Empty) instead of dropping it, so the whisper is journaled
            // truthfully; per-channel routing is deliberately not guessed (there is no channel on the wire).
            // In a single-account self-host the bot IS a channel, so the resolver already attributed it above.
            if (subscriptionType == "user.whisper.message")
            {
                tenant = Guid.Empty;
            }
            else
            {
                _logger.LogDebug(
                    "EventSub notification {Type} for unknown Twitch channel {TwitchId} — skipping",
                    subscriptionType,
                    twitchBroadcasterUserId
                );
                return;
            }
        }

        // An event that was still under way when the bot left, or a subscription Twitch did not drop.
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        if (await ChannelOpenness.HasLeftAsync(db, tenant.Value, ct))
            return;

        if (tenant.Value != Guid.Empty)
            _lastEventAtByTenant[tenant.Value] = _clock.GetUtcNow();

        EventSubNotification notification = new()
        {
            MessageId = messageId,
            MessageTimestamp = messageTimestamp,
            SubscriptionType = subscriptionType,
            SubscriptionVersion = subscriptionVersion,
            SubscriptionId = subscriptionId,
            BroadcasterId = tenant.Value,
            TwitchBroadcasterUserId = twitchBroadcasterUserId,
            Event = @event,
        };

        INotificationDispatcher dispatcher =
            scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
        Result<NotificationDispatchResult> dispatched = await dispatcher.DispatchAsync(
            notification,
            ct
        );
        if (dispatched.IsFailure)
            _logger.LogError(
                "EventSub dispatch failed for {Type}: {Error}",
                subscriptionType,
                dispatched.ErrorMessage
            );
    }

    public async Task OnSessionDisconnectedAsync(
        string ownerKey,
        string? sessionId,
        string reason,
        TimeSpan nextRetryIn,
        CancellationToken ct
    )
    {
        Guid disconnectedBroadcasterId = Guid.TryParse(ownerKey, out Guid parsedOwner) switch
        {
            true => parsedOwner,
            false => Guid.Empty,
        };

        await _eventBus.PublishAsync(
            new EventSubDisconnectedEvent
            {
                BroadcasterId = disconnectedBroadcasterId,
                Transport = _transport.Kind,
                SessionId = sessionId,
                Reason = reason,
                NextRetryIn = nextRetryIn,
                OccurredAt = _clock.GetUtcNow(),
            },
            ct
        );
    }

    public async Task OnRevocationAsync(
        string twitchSubscriptionId,
        string subscriptionType,
        string status,
        string twitchBroadcasterUserId,
        CancellationToken ct
    )
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        EventSubSubscription? row = await db.EventSubSubscriptions.FirstOrDefaultAsync(
            s => s.TwitchSubscriptionId == twitchSubscriptionId,
            ct
        );

        Guid broadcasterId = row?.BroadcasterId ?? Guid.Empty;
        if (row is not null)
        {
            string old = row.Status;
            row.Status = "revoked";
            row.Enabled = false;
            row.LastError = status;
            await db.SaveChangesAsync(ct);

            await PublishStatusChangedAsync(row, old, "revoked", status, ct);
        }

        _logger.LogWarning(
            "EventSub subscription revoked: {SubId} ({Type}, {Status})",
            twitchSubscriptionId,
            subscriptionType,
            status
        );

        await _eventBus.PublishAsync(
            new EventSubRevokedEvent
            {
                BroadcasterId = broadcasterId,
                TwitchSubscriptionId = twitchSubscriptionId,
                EventType = subscriptionType,
                Status = status,
                OccurredAt = _clock.GetUtcNow(),
            },
            ct
        );
    }

    // ── IEventSource ────────────────────────────────────────────────────────

    public async Task<Result> EnsureSubscribedAsync(
        Guid broadcasterId,
        IReadOnlyCollection<string> eventTypes,
        CancellationToken ct = default
    )
    {
        // A channel the bot left wants no topics, so nothing is missing: a token refresh or a restart must not
        // bring the bot back.
        await using (AsyncServiceScope scope = _scopeFactory.CreateAsyncScope())
        {
            IApplicationDbContext db =
                scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            if (await ChannelOpenness.HasLeftAsync(db, broadcasterId, ct))
                return Result.Success();
        }

        // Subscribe cost-0 topics (chat + the chat-read set) first — they never hit the WebSocket cost cap,
        // so chat lands even when the cost-1 topics have exhausted it, and ahead of the general Helix rate burn.
        IEnumerable<string> ordered = eventTypes.OrderByDescending(
            EventSubConditionBuilder.IsCost0Topic
        );
        List<string> failures = [];
        foreach (string eventType in ordered)
        {
            Result<EventSubSubscriptionDto> result = await SubscribeAsync(
                broadcasterId,
                eventType,
                ct
            );
            if (result.IsFailure)
                failures.Add($"{eventType}: {result.ErrorMessage}");
        }

        return (failures.Count == 0) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                $"Failed to subscribe {failures.Count} event type(s).",
                "SERVICE_UNAVAILABLE",
                string.Join("; ", failures)
            ),
        };
    }

    public async Task<Result> UnsubscribeAllAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        if (!MayOwnSubscriptions)
            return Result.Failure(StandbyMessage, "SERVICE_UNAVAILABLE");

        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.Where(s => s.BroadcasterId == broadcasterId)
            .ToListAsync(ct);

        foreach (EventSubSubscription row in rows)
        {
            if (row.TwitchSubscriptionId is { } id)
                await DeleteAtTwitchAsync(row, id, ct);

            string old = row.Status;
            row.Status = "revoked";
            row.Enabled = false;
            row.DeletedAt = _clock.GetUtcNow().UtcDateTime;
            await PublishStatusChangedAsync(row, old, "revoked", null, ct);
        }

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }

    public EventSourceHealth Health
    {
        get
        {
            // Connected once the bot session (which carries every channel's chat-read topics) has a session id;
            // non-WebSocket transports report connected via their own liveness.
            // In conduit mode the shard session carries every subscription, so "connected" means that session
            // is open AND bound to a shard — an unbound session receives nothing.
            bool connected = _conduitMode switch
            {
                true => _transport.CurrentSessionId(EventSubOwnerKeys.ConduitShard) is not null
                    && _conduits?.ClaimedShardId is not null,
                false => (_transport as WebSocketEventSubTransport)?.SessionId is not null
                    || _transport.Kind != EventSubTransportKind.WebSocket,
            };
            DateTimeOffset? lastReconnect = (
                _transport as WebSocketEventSubTransport
            )?.LastReconnectAt;
            return new(
                connected,
                _transport.Kind,
                _activeSubscriptionCount,
                _lastEventAt,
                lastReconnect
            );
        }
    }

    // ── ITwitchEventSubService ──────────────────────────────────────────────

    public async Task<Result<EventSubSubscriptionDto>> SubscribeAsync(
        Guid broadcasterId,
        string eventType,
        CancellationToken ct = default
    )
    {
        // Single-flight per (tenant, topic): the post-welcome re-register and an explicit reconcile both reach
        // here for the same row, and each reads it before either has saved the create. Without the gate both
        // POST the topic onto the same session. The second caller waits, then re-reads the row the first one
        // enabled and adopts it instead of POSTing again.
        SemaphoreSlim gate = _subscribeGates.GetOrAdd(
            $"{broadcasterId:N}:{eventType}",
            _ => new SemaphoreSlim(1, 1)
        );
        await gate.WaitAsync(ct);
        try
        {
            return await SubscribeCoreAsync(broadcasterId, eventType, ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<Result<EventSubSubscriptionDto>> SubscribeCoreAsync(
        Guid broadcasterId,
        string eventType,
        CancellationToken ct
    )
    {
        if (!MayOwnSubscriptions)
            return StandbyRefusal<EventSubSubscriptionDto>();

        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        ITwitchIdentityResolver resolver =
            scope.ServiceProvider.GetRequiredService<ITwitchIdentityResolver>();

        // Asked per topic as well: a leave can land halfway through a subscribe round of ~74 topics.
        if (await ChannelOpenness.HasLeftAsync(db, broadcasterId, ct))
            return Result.Failure<EventSubSubscriptionDto>(
                "The bot left this channel.",
                TwitchErrorCodes.Forbidden
            );

        // Guid.Empty is the PLATFORM tenant — a topic owned by the bot identity itself (user.whisper.message:
        // one inbox, one subscription, every channel). It has no Twitch channel id; its condition slot is
        // filled by the bot's own user id below.
        bool isPlatformTenant = broadcasterId == Guid.Empty;
        string? twitchId = isPlatformTenant switch
        {
            true => null,
            false => await resolver.GetTwitchChannelIdAsync(broadcasterId, ct),
        };
        if (twitchId is null && !isPlatformTenant)
            return Result.Failure<EventSubSubscriptionDto>(
                "No Twitch channel id for the tenant.",
                "NOT_FOUND"
            );

        // The shared bot's Twitch user id fills the user_id slot of its topics (chat-read + the bot's whispers).
        // Null where the streamer reads their own chat; broadcaster-owned topics ignore it.
        string? botTwitchUserId = await LoadBotTwitchUserIdAsync(db, broadcasterId, ct);

        // A platform-plane subscription IS the bot identity's: without a platform bot there is nothing to
        // subscribe as (the broadcaster-id fallback is a per-channel concept).
        if (isPlatformTenant && botTwitchUserId is null)
            return NoPlatformBotIdentity();

        // For the platform tenant the broadcaster slot is the bot's own id (guarded non-null above): its
        // topics are UserOnly-shaped, so the value only ever lands in the user_id slot anyway.
        IReadOnlyDictionary<string, string> condition = _conditionBuilder.BuildCondition(
            eventType,
            twitchId ?? botTwitchUserId!,
            botTwitchUserId
        );
        string version = _conditionBuilder.GetVersion(eventType);
        EventSubTokenOwnerKind tokenOwner = TokenOwnerFor(broadcasterId, eventType, condition);

        // A moderator-plane topic on a channel with no broadcaster token is authorized by the highest-ranked
        // moderator who holds their own Twitch grant. The system uses the highest authority it has; what each
        // person may see and change stays decided by their own role.
        EventSubActingModerator? acting = isPlatformTenant switch
        {
            true => null,
            false => await ActingModeratorForAsync(
                scope.ServiceProvider,
                broadcasterId,
                eventType,
                ct
            ),
        };

        // IgnoreQueryFilters: a row retired by UnsubscribeAllAsync (suspend) is soft-deleted but still holds its
        // key in the unique index, which ignores DeletedAt. Missing it here would INSERT a duplicate (23505).
        // The explicit BroadcasterId match keeps the lookup tenant-bound without the filter.
        EventSubSubscription? row = await db
            .EventSubSubscriptions.IgnoreQueryFilters()
            .FirstOrDefaultAsync(
                s =>
                    s.BroadcasterId == broadcasterId
                    && s.Provider == "twitch"
                    && s.EventType == eventType
                    && s.Version == version,
                ct
            );
        if (row is { DeletedAt: not null })
            ReviveRetiredRow(row);

        // Before the grant gate: a new sign-in must resume at once, whatever refusal the row still carries.
        if (
            acting is null
            && tokenOwner == EventSubTokenOwnerKind.Broadcaster
            && await BotChannelAccessRules.IsDisconnectedAsync(db, broadcasterId, ct)
        )
        {
            await ParkRefusedRowAsync(db, row, ct);
            return Result.Failure<EventSubSubscriptionDto>(
                DisconnectedMessage,
                TwitchErrorCodes.NoToken
            );
        }

        if (
            EventSubConditionBuilder.IsCost0Topic(eventType)
            && await HoldsBanAsync(db, broadcasterId, eventType, ct)
        )
        {
            // Saves a row that was just revived; it stays revoked for as long as the ban lasts.
            await db.SaveChangesAsync(ct);
            return Result.Failure<EventSubSubscriptionDto>(
                BannedMessage,
                TwitchErrorCodes.Forbidden
            );
        }

        // Checked BEFORE the session is ensured: a held topic must neither re-POST nor (re)open its owner's
        // session. A session opened only for refused topics carries nothing, Twitch closes it (4003), and a
        // parked owner would be pulled straight back into that loop by every reconcile.
        if (row is not null && await GrantGateHoldAsync(db, row, tokenOwner, ct) is { } heldCode)
            return Result.Failure<EventSubSubscriptionDto>(row.LastError!, heldCode);

        // Conduit mode: the topic lives on the conduit, where it outlives every session (twitch-eventsub §10).
        // A topic the conduit refuses for want of a grant falls through to its owner's WebSocket session below.
        if (_conduitMode && _conduits?.ConduitId is { } conduitId)
        {
            (Result<EventSubSubscriptionDto>? onConduit, row) = await SubscribeOnConduitAsync(
                db,
                row,
                broadcasterId,
                eventType,
                version,
                twitchId,
                botTwitchUserId,
                tokenOwner,
                conduitId,
                acting?.TwitchUserId,
                ct
            );
            if (onConduit is not null)
                return onConduit;
        }

        // A moderator's grant creates its topics on the conduit only: a WebSocket session belongs to one user, and
        // the broadcaster's or bot's session cannot carry a topic the moderator authorized.
        if (acting is not null)
            return Result.Failure<EventSubSubscriptionDto>(
                "A moderator's topic needs conduit mode, and the conduit did not take it.",
                "MODERATOR_TOPIC_NEEDS_CONDUIT"
            );

        // Ensure the WebSocket session this topic must ride is live, and post the create onto it. A topic rides
        // its token owner's session: bot-owned topics (chat-read) ride the bot's session; a broadcaster's
        // authorized topics ride that broadcaster's OWN session — Twitch rejects subs from different users on one
        // session ("websocket transport cannot have subscriptions created by different users").
        // A topic that already failed for want of the broadcaster's token stays off the wire until the broadcaster
        // connects Twitch. Opening its session again leaves it empty: Twitch closes it (4003) and rate-limits the
        // reconnects (429).
        if (
            row?.LastError?.StartsWith(NoTokenMessage, StringComparison.Ordinal) == true
            && await LacksBroadcasterTokenAsync(db, broadcasterId, tokenOwner, ct)
        )
            return Result.Failure<EventSubSubscriptionDto>(
                NoTokenMessage,
                TwitchErrorCodes.NoToken
            );

        string ownerKey = EventSubOwnerKeys.For(
            broadcasterId,
            tokenOwner == EventSubTokenOwnerKind.Broadcaster
        );
        Result<EventSubTransportHandle> session = await _transport.EnsureSessionAsync(ownerKey, ct);
        if (session.IsFailure)
            return Result.Failure<EventSubSubscriptionDto>(
                session.ErrorMessage!,
                session.ErrorCode
            );
        EventSubTransportHandle handle = session.Value;

        // Idempotent upsert on (BroadcasterId, Provider, EventType, Version).
        bool isNew = row is null;
        row = await UpsertRowAsync(db, row, broadcasterId, eventType, version, condition, ct);
        string oldStatus = isNew ? "none" : row.Status;

        // Idempotent adopt (skip the Twitch POST) only for an already-`enabled` row on the CURRENT session — it is
        // live at Twitch, so re-POSTing it would only 409. Everything else (pending / failed / legacy deferred)
        // falls through to a create so it retries every reconcile until it lands.
        string? currentSession = handle.SessionId;
        if (
            !isNew
            && row is { Status: "enabled", TwitchSubscriptionId: not null }
            && currentSession is not null
            && row.SessionId == currentSession
        )
            return Result.Success(ToDto(row));

        // Create at Twitch via the transport (idempotent at our layer; Twitch 409 on an exact duplicate).
        EventSubSubscriptionRequest request = new()
        {
            BroadcasterId = broadcasterId,
            TwitchBroadcasterUserId = twitchId ?? botTwitchUserId!,
            // Twitch is asked for the WIRE type; our registry row keeps the catalogue key. They differ for
            // exactly one topic — channel.raid.out is a second channel.raid subscription keyed on the
            // raider — and the row has to stay distinct so each direction owns its own lifecycle.
            EventType = _conditionBuilder.GetWireType(eventType),
            Version = version,
            Condition = condition,
            UserAccessTokenOwner = tokenOwner,
        };

        Result<TwitchSubscriptionResult> created = await _transport.CreateSubscriptionAsync(
            request,
            handle,
            ct
        );

        if (created.IsFailure)
        {
            // A 409 whose winner already enabled this exact (type+condition) on the CURRENT session must not be
            // downgraded: re-read fresh (a concurrent create runs on its own DbContext, so the tracked row is
            // stale) and keep the enabled row instead of clobbering it back to pending.
            if (created.ErrorCode == TwitchErrorCodes.Conflict)
            {
                var live = await db
                    .EventSubSubscriptions.AsNoTracking()
                    .Where(s => s.Id == row.Id)
                    .Select(s => new { s.Status, s.SessionId })
                    .FirstOrDefaultAsync(ct);
                if (
                    live is { Status: "enabled" }
                    && currentSession is not null
                    && live.SessionId == currentSession
                )
                    return Result.Success(ToDto(row));

                // The registry lost this row's id (a stale-session cleanup raced the create) while Twitch
                // still holds the subscription on the CURRENT session: adopt it. Parking the row `pending`
                // would re-POST — and 409 — on every reconcile, forever.
                if (currentSession is not null && !isPlatformTenant)
                {
                    TwitchSubscriptionResult? adoptable = await FindLiveAtTwitchAsync(
                        broadcasterId,
                        request.EventType,
                        version,
                        condition,
                        currentSession,
                        ct
                    );
                    if (adoptable is not null)
                    {
                        await AdoptLiveAsync(db, row, adoptable, oldStatus, ct);
                        return Result.Success(ToDto(row));
                    }
                }
            }

            return await RecordCreateFailureAsync(
                db,
                row,
                oldStatus,
                created,
                broadcasterId,
                eventType,
                tokenOwner,
                ct
            );
        }

        // A topic that fell back from the conduit (or a conduit-mode instance that lost its app token) leaves
        // its conduit subscription behind; it would only feed a conduit nobody reads, so retire it.
        if (row is { ConduitId: not null, TwitchSubscriptionId: { } conduitSubscriptionId })
            await _transport.DeleteConduitSubscriptionAsync(conduitSubscriptionId, ct);

        row.TwitchSubscriptionId = created.Value.TwitchSubscriptionId;
        row.SessionId = created.Value.SessionId;
        row.ConduitId = null;
        row.Transport = EventSubTransportKind.WebSocket.ToString().ToLowerInvariant();
        row.Cost = created.Value.Cost;
        row.Status = created.Value.Status == "enabled" ? "enabled" : created.Value.Status;
        ClearErrorUnlessBanned(row);
        await db.SaveChangesAsync(ct);

        // A re-home onto a fresh session keeps the status "enabled" — that is not a status change; only a
        // real transition (none/pending/failed → enabled) is journal-worthy.
        if (oldStatus != row.Status)
            await PublishStatusChangedAsync(row, oldStatus, row.Status, null, ct);
        return Result.Success(ToDto(row));
    }

    /// <summary>
    /// Records a failed create on its registry row and raises the reauth prompt it implies — once per
    /// transition, never once per reconcile. Shared by the WebSocket and the conduit create paths.
    /// </summary>
    private async Task<Result<EventSubSubscriptionDto>> RecordCreateFailureAsync(
        IApplicationDbContext db,
        EventSubSubscription row,
        string oldStatus,
        Result<TwitchSubscriptionResult> created,
        Guid broadcasterId,
        string eventType,
        EventSubTokenOwnerKind tokenOwner,
        CancellationToken ct
    )
    {
        // The slow check for a lifted ban was refused: the ban lasts, and nobody needs to sign in again for it.
        if (row.LastError == BotChannelAccessRules.BannedReason)
        {
            row.Status = "revoked";
            row.Enabled = false;
            await db.SaveChangesAsync(ct);
            return Result.Failure<EventSubSubscriptionDto>(
                created.ErrorMessage!,
                created.ErrorCode,
                created.ErrorDetail
            );
        }

        // Map the failure to a retryable / terminal status instead of a permanent "failed":
        //  - Conflict (409): an identical sub still lingers from a dead session inside Twitch's ~1-min GC
        //    window → "pending" so the next reconcile retries once it clears (expected, transient).
        //  - RateLimited (429): a transient burst limit while re-registering a channel's ~50 topics → "pending"
        //    so the reconcile retries. (Per-broadcaster sessions removed the old cost-cap 429: a broadcaster's
        //    topics are cost-0 on their OWN per-user-token budget, so a 429 is always transient rate-limiting,
        //    never a permanent cost exhaustion — the previous "deferred / park for the conduit" was obsolete.)
        //  - otherwise → "failed" (keeps the 403 missing-scope / authorization paths below intact).
        string? missingScope = ExtractMissingScope(created.ErrorDetail);
        bool authorizationFailure =
            missingScope is null && IsMissingAuthorizationMessage(created.ErrorDetail);
        bool beta = row.Version == EventSubTopicRules.BetaVersion;
        List<string>? grantedAtFailure = authorizationFailure switch
        {
            true => await GetOwnerGrantedScopesAsync(db, broadcasterId, tokenOwner, ct),
            false => null,
        };

        // Twitch's unnamed refusal of a scope-gated topic: when the stored grants lack the scope the topic
        // needs, record it as that missing scope, so the streamer is told exactly what to grant.
        if (
            authorizationFailure
            && !beta
            && grantedAtFailure is not null
            && EventSubTopicRules.RequiredScope(eventType) is { } requiredScope
            && !grantedAtFailure.Contains(requiredScope, StringComparer.OrdinalIgnoreCase)
        )
        {
            missingScope = requiredScope;
            authorizationFailure = false;
        }
        string? previousError = row.LastError;
        row.Status = created.ErrorCode switch
        {
            TwitchErrorCodes.Conflict => "pending",
            TwitchErrorCodes.RateLimited => "pending",
            _ => "failed",
        };
        // A missing-scope failure stores the parseable scope message so the pre-create gate above holds
        // the topic until the grant changes. An unnamed authorization failure stores Twitch's own message
        // plus the grant-set fingerprint at the moment of failure, so the gate can tell a stale retry
        // (same grants) apart from a genuine re-grant attempt (different grants). Anything else keeps
        // Twitch's error message as-is.
        if (missingScope is not null)
            row.LastError = $"Missing required scope {missingScope}";
        else if (authorizationFailure)
        {
            // The refusal time starts the back-off; the grant hash tells a re-grant from the same grants.
            long refusedAt = _clock.GetUtcNow().ToUnixTimeSeconds();
            row.LastError =
                $"{created.ErrorDetail} [grants:{GrantHash(grantedAtFailure)}] [at:{refusedAt}]";
        }
        else
            row.LastError = created.ErrorMessage;
        await db.SaveChangesAsync(ct);

        // Journal / log / notify only an actual TRANSITION. A reconcile re-hitting the same failure is a
        // no-op fact — publishing it every cycle flooded the journal (~84k rows/day at 60 blocked topics
        // × 5 channels × 288 cycles) and re-spammed the reauth surface.
        bool transitioned =
            oldStatus != row.Status
            || !string.Equals(previousError, row.LastError, StringComparison.Ordinal);
        if (transitioned)
        {
            await PublishStatusChangedAsync(row, oldStatus, row.Status, row.LastError, ct);

            // Log the full Twitch error body to diagnose real failures (400/403/etc.). A 409 conflict is
            // the expected transient during the stale-session GC window — don't spam the log with it.
            if (
                !string.IsNullOrEmpty(created.ErrorDetail)
                && created.ErrorCode != TwitchErrorCodes.Conflict
            )
                _logger.LogWarning(
                    "EventSub subscription {EventType} for {BroadcasterId} error detail: {Detail}",
                    eventType,
                    broadcasterId,
                    created.ErrorDetail
                );

            // When Twitch 403 body says "Missing required scope <scope>", publish the reauth event so
            // MissingScopeRecordingHandler can record it and the dashboard can surface an action-required
            // flow — once per discovery, not once per reconcile.
            if (missingScope is not null)
            {
                _logger.LogWarning(
                    "EventSub subscription {EventType} for {BroadcasterId} blocked: missing scope '{Scope}'",
                    eventType,
                    broadcasterId,
                    missingScope
                );
                await _eventBus.PublishAsync(
                    new TwitchHelixReauthRequiredEvent
                    {
                        BroadcasterId = broadcasterId,
                        Provider = "twitch",
                        ServiceName = "twitch",
                        Reason = "missing_scope",
                        MissingScope = missingScope,
                    },
                    ct
                );
            }
            // "subscription missing proper authorization" is Twitch's OTHER terminal 403 for a create —
            // it names no specific scope (unlike the branch above), so it is surfaced as a plain
            // unauthorized re-grant prompt instead of a scope gap. Same one-shot-per-transition rule.
            else if (authorizationFailure && beta)
            {
                // A beta topic is refused on every channel: an operator-side gap, nothing the streamer can fix.
                _logger.LogInformation(
                    "EventSub beta topic {EventType} refused by Twitch for {BroadcasterId}; skipped until the back-off ends",
                    eventType,
                    broadcasterId
                );
            }
            else if (authorizationFailure)
            {
                _logger.LogWarning(
                    "EventSub subscription {EventType} for {BroadcasterId} blocked: missing proper authorization",
                    eventType,
                    broadcasterId
                );
                await _eventBus.PublishAsync(
                    new TwitchHelixReauthRequiredEvent
                    {
                        BroadcasterId = broadcasterId,
                        Provider = "twitch",
                        ServiceName = "twitch",
                        Reason = "unauthorized",
                        MissingScope = null,
                    },
                    ct
                );
            }
        }

        return Result.Failure<EventSubSubscriptionDto>(
            created.ErrorMessage!,
            created.ErrorCode,
            created.ErrorDetail
        );
    }

    // The moderator who authorizes a moderator-plane topic on a channel with no broadcaster token; null for an
    // onboarded channel (the broadcaster authorizes), for any other topic, and where no selector is registered.
    private async Task<EventSubActingModerator?> ActingModeratorForAsync(
        IServiceProvider services,
        Guid broadcasterId,
        string eventType,
        CancellationToken ct
    )
    {
        if (!_conditionBuilder.IsModeratorPlaneTopic(eventType))
            return null;

        IEventSubActingModeratorSelector? selector =
            services.GetService<IEventSubActingModeratorSelector>();
        return selector is null ? null : await selector.SelectAsync(broadcasterId, ct);
    }

    /// <summary>
    /// Subscribes one topic on the conduit. Returns a null outcome when the conduit refused it for want of a
    /// grant (the app-token path needs e.g. the broadcaster's <c>channel:bot</c> or the bot's <c>user:bot</c>):
    /// the caller then keeps the channel working on the owner's WebSocket session instead.
    /// </summary>
    private async Task<(
        Result<EventSubSubscriptionDto>? Outcome,
        EventSubSubscription? Row
    )> SubscribeOnConduitAsync(
        IApplicationDbContext db,
        EventSubSubscription? row,
        Guid broadcasterId,
        string eventType,
        string version,
        string? twitchId,
        string? botTwitchUserId,
        EventSubTokenOwnerKind tokenOwner,
        string conduitId,
        string? actingModeratorTwitchUserId,
        CancellationToken ct
    )
    {
        if (twitchId is null && botTwitchUserId is null)
            return (NoPlatformBotIdentity(), row);

        // A topic the conduit already refused under this very grant set stays on its WebSocket session: no POST,
        // and no retire of the live WebSocket subscription (that delete + re-create is a gap in which chat is lost).
        // The acting moderator and the reader are part of the grant: a different account is a new grant set.
        string grantFingerprint =
            await ConduitGrantFingerprintAsync(db, broadcasterId, ct)
            + $"|moderator:{actingModeratorTwitchUserId}|reader:{botTwitchUserId}";
        if (
            row is { ConduitId: null }
            && _conduitRefusals.TryGetValue(
                (broadcasterId, eventType),
                out (string Fingerprint, DateTimeOffset RefusedAt) refusal
            )
            && refusal.Fingerprint == grantFingerprint
            && _clock.GetUtcNow() - refusal.RefusedAt < ConduitRefusalRetry
        )
            return (null, row);

        bool isNew = row is null;
        IReadOnlyDictionary<string, string> condition = _conditionBuilder.BuildCondition(
            eventType,
            twitchId ?? botTwitchUserId!,
            botTwitchUserId,
            actingModeratorTwitchUserId
        );
        row = await UpsertRowAsync(db, row, broadcasterId, eventType, version, condition, ct);
        string oldStatus = isNew ? "none" : row.Status;

        // Already live on this conduit: nothing to do, whichever instance created it. This is what makes a
        // takeover free — the successor's startup reconcile adopts every row without one Twitch call.
        if (
            !isNew
            && row is { Status: "enabled", TwitchSubscriptionId: not null }
            && row.ConduitId == conduitId
        )
            return (Result.Success(ToDto(row)), row);

        await RetireStaleSubscriptionAsync(db, row, ct);

        EventSubSubscriptionRequest request = new()
        {
            BroadcasterId = broadcasterId,
            TwitchBroadcasterUserId = twitchId ?? botTwitchUserId!,
            EventType = _conditionBuilder.GetWireType(eventType),
            Version = version,
            Condition = condition,
            UserAccessTokenOwner = (actingModeratorTwitchUserId is null) switch
            {
                true => tokenOwner,
                false => EventSubTokenOwnerKind.Moderator,
            },
        };
        Result<TwitchSubscriptionResult> created = await CreateOnConduitAsync(
            request,
            conduitId,
            ct
        );

        if (created is { IsFailure: true, ErrorCode: TwitchErrorCodes.Conflict })
        {
            // Twitch already holds this exact key. Two creates race at a takeover (the channel sync and the
            // onboarding seed both post it); the loser's 409 must never park the winner's saved row pending —
            // that re-POSTs, and 409s, every reconcile forever while the topic is live and delivering.
            EventSubSubscription? winner = await ReadEnabledOnConduitAsync(
                db,
                row.Id,
                conduitId,
                ct
            );
            if (winner is not null)
                return (Result.Success(ToDto(winner)), row);

            Guid? creator = DeleteOwnerFor(row);
            TwitchSubscriptionResult? existing = await FindConflictingSubscriptionAsync(
                created.ErrorDetail,
                request,
                creator,
                conduitId,
                ct
            );
            if (existing is { Status: "enabled" } && existing.ConduitId == conduitId)
            {
                // Ours, live on this conduit, and the registry lost its id: bind the row to it.
                await AdoptLiveAsync(db, row, existing, oldStatus, ct);
                return (Result.Success(ToDto(row)), row);
            }

            if (existing is { SessionId: not null })
            {
                // A stale WebSocket subscription of ours holds the key (twitch-eventsub §10 point 10, for a
                // row that had already forgotten it). Delete it as its creator, then post the create once more.
                await _transport.DeleteSubscriptionAsync(
                    existing.TwitchSubscriptionId,
                    creator,
                    ct
                );
                created = await CreateOnConduitAsync(request, conduitId, ct);
            }
        }

        if (created.IsFailure)
        {
            if (IsConduitRefusal(created))
            {
                _conduitRefusals[(broadcasterId, eventType)] = (
                    grantFingerprint,
                    _clock.GetUtcNow()
                );
                _logger.LogInformation(
                    "EventSub: conduit refused {EventType} for {BroadcasterId} ({Detail}) — it rides the owner's WebSocket session instead",
                    eventType,
                    broadcasterId,
                    created.ErrorDetail ?? created.ErrorMessage
                );
                return (null, row);
            }

            return (
                await RecordCreateFailureAsync(
                    db,
                    row,
                    oldStatus,
                    created,
                    broadcasterId,
                    eventType,
                    tokenOwner,
                    ct
                ),
                row
            );
        }

        row.TwitchSubscriptionId = created.Value.TwitchSubscriptionId;
        row.ConduitId = conduitId;
        row.SessionId = null;
        row.Transport = EventSubTransportKind.Conduit.ToString().ToLowerInvariant();
        row.Cost = created.Value.Cost;
        row.Status = created.Value.Status == "enabled" ? "enabled" : created.Value.Status;
        ClearErrorUnlessBanned(row);
        await db.SaveChangesAsync(ct);

        if (oldStatus != row.Status)
            await PublishStatusChangedAsync(row, oldStatus, row.Status, null, ct);
        return (Result.Success(ToDto(row)), row);
    }

    /// <summary>
    /// A conduit create the app token cannot make for this channel yet: no app token at all, or Twitch's 401/403
    /// for a grant the app-token path needs and the owner's own token does not (twitch-eventsub §10 point 8).
    /// </summary>
    private static bool IsConduitRefusal(Result<TwitchSubscriptionResult> created) =>
        created.ErrorCode is TwitchErrorCodes.NoToken or TwitchErrorCodes.Unauthorized
        || ExtractMissingScope(created.ErrorDetail) is not null
        || IsMissingAuthorizationMessage(created.ErrorDetail);

    /// <summary>
    /// What the app-token path reads for a channel: the broadcaster's grants (<c>channel:bot</c>) and the bot's
    /// (<c>user:bot</c>). Any re-grant, new connection or new bot account changes it.
    /// </summary>
    private static async Task<string> ConduitGrantFingerprintAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        List<string>? broadcasterGrants = await GetOwnerGrantedScopesAsync(
            db,
            broadcasterId,
            EventSubTokenOwnerKind.Broadcaster,
            ct
        );
        List<string>? botGrants = await GetOwnerGrantedScopesAsync(
            db,
            broadcasterId,
            EventSubTokenOwnerKind.Bot,
            ct
        );
        return $"{GrantFingerprint(broadcasterGrants)}|{GrantFingerprint(botGrants)}";
    }

    private Task<Result<TwitchSubscriptionResult>> CreateOnConduitAsync(
        EventSubSubscriptionRequest request,
        string conduitId,
        CancellationToken ct
    ) =>
        _transport.CreateSubscriptionAsync(
            request,
            new EventSubTransportHandle
            {
                Kind = EventSubTransportKind.Conduit,
                ConduitId = conduitId,
            },
            ct
        );

    /// <summary>
    /// The row as the database holds it NOW, when a concurrent create already enabled it on this conduit —
    /// or null. Read untracked: the caller's tracked copy predates the winner's save.
    /// </summary>
    private static async Task<EventSubSubscription?> ReadEnabledOnConduitAsync(
        IApplicationDbContext db,
        Guid rowId,
        string conduitId,
        CancellationToken ct
    )
    {
        EventSubSubscription? fresh = await db
            .EventSubSubscriptions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == rowId, ct);
        return (
            fresh is { Status: "enabled", TwitchSubscriptionId: not null }
            && fresh.ConduitId == conduitId
        ) switch
        {
            true => fresh,
            false => null,
        };
    }

    /// <summary>
    /// The subscription a conduit create 409'd against, or null when no token of ours can see one. Twitch names
    /// it in the error body (<c>subscription already exists; id=…</c>): the app token sees it when it is a
    /// conduit subscription, the creating user's token when it is a WebSocket one. A body without an id falls
    /// back to the conduit listing for this user, matched on the 409 key (type + version + condition).
    /// </summary>
    private async Task<TwitchSubscriptionResult?> FindConflictingSubscriptionAsync(
        string? errorDetail,
        EventSubSubscriptionRequest request,
        Guid? creatorBroadcasterId,
        string conduitId,
        CancellationToken ct
    )
    {
        string? conflictingId = ExtractConflictingSubscriptionId(errorDetail);
        if (conflictingId is null)
            return await FindLiveOnConduitAsync(request, conduitId, ct);

        Result<TwitchSubscriptionResult?> onApp = await _transport.GetConduitSubscriptionAsync(
            conflictingId,
            ct
        );
        if (onApp is { IsSuccess: true, Value: not null })
            return onApp.Value;

        Result<TwitchSubscriptionResult?> onCreator = await _transport.GetSubscriptionAsync(
            conflictingId,
            creatorBroadcasterId,
            ct
        );
        return onCreator.IsSuccess ? onCreator.Value : null;
    }

    private async Task<TwitchSubscriptionResult?> FindLiveOnConduitAsync(
        EventSubSubscriptionRequest request,
        string conduitId,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<TwitchSubscriptionResult>> listed =
            await _transport.ListConduitSubscriptionsAsync(request.TwitchBroadcasterUserId, ct);
        return listed.IsFailure switch
        {
            true => null,
            false => listed.Value.FirstOrDefault(s =>
                s.Status == "enabled"
                && s.ConduitId == conduitId
                && s.Type == request.EventType
                && s.Version == request.Version
                && s.Condition is not null
                && SameCondition(s.Condition, request.Condition)
            ),
        };
    }

    /// <summary>The <c>id=…</c> Twitch appends to a 409 body, or null when the body names none.</summary>
    private static string? ExtractConflictingSubscriptionId(string? errorDetail)
    {
        const string marker = "id=";
        int start = errorDetail?.IndexOf(marker, StringComparison.OrdinalIgnoreCase) ?? -1;
        if (start < 0)
            return null;

        start += marker.Length;
        int end = start;
        while (
            end < errorDetail!.Length
            && (char.IsAsciiLetterOrDigit(errorDetail[end]) || errorDetail[end] == '-')
        )
            end++;
        return end > start ? errorDetail[start..end] : null;
    }

    /// <summary>
    /// Moves a row off its old subscription before it is created on the current conduit: a per-owner
    /// WebSocket one (the migration of twitch-eventsub §10 point 10, deleted with the owner's own token) or
    /// one on a conduit this deployment replaced (deleted with the app token). The topic never exists twice
    /// and never delivers twice.
    /// </summary>
    private async Task RetireStaleSubscriptionAsync(
        IApplicationDbContext db,
        EventSubSubscription row,
        CancellationToken ct
    )
    {
        if (row.TwitchSubscriptionId is not { } staleSubscriptionId)
            return;

        // Either a per-owner WebSocket subscription, or one on a conduit this deployment replaced.
        await DeleteAtTwitchAsync(row, staleSubscriptionId, ct);
        row.TwitchSubscriptionId = null;
        row.SessionId = null;
        row.ConduitId = null;
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// The shared bot's Twitch user id: fills the user_id slot of BOT-OWNED topics (chat-read + the bot's
    /// whispers). Null where the streamer did not pick the shared bot: a reader is a member of the chat, so
    /// there the streamer's own account reads it.
    /// </summary>
    private static async Task<string?> LoadBotTwitchUserIdAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        if (
            broadcasterId != Guid.Empty
            && !await ChannelVoices.IsSharedBotAsync(db, broadcasterId, ct)
        )
            return null;

        return await BotChannelAccessRules.PlatformBotTwitchUserIdAsync(db, ct);
    }

    /// <summary>
    /// True while a ban keeps this chat topic off the wire. Only the message topic is still asked for, once per
    /// sweep: that is the check for a lifted ban, and it posts nothing in chat. Once it has stayed live for
    /// <see cref="BanProbation"/> the ban is over and every chat topic comes back.
    /// </summary>
    private async Task<bool> HoldsBanAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        string eventType,
        CancellationToken ct
    )
    {
        List<EventSubSubscription> banRows = await BotChannelAccessRules
            .BanRows(db, broadcasterId)
            .ToListAsync(ct);
        if (banRows.Count == 0)
            return false;

        // A ban of the shared bot never stops the streamer's own account from reading the chat.
        bool sharedBotReads = await ChannelVoices.IsSharedBotAsync(db, broadcasterId, ct);
        string? botTwitchUserId = await BotChannelAccessRules.PlatformBotTwitchUserIdAsync(db, ct);
        DateTime provenBefore = _clock.GetUtcNow().UtcDateTime - BanProbation;
        bool isOver =
            !sharedBotReads
            || !banRows.Exists(r => BotChannelAccessRules.IsBanOf(r, botTwitchUserId))
            || banRows.Exists(r =>
                r is { EventType: BanCheckTopic, Status: "enabled" } && r.UpdatedAt <= provenBefore
            );
        if (!isOver)
            return eventType != BanCheckTopic;

        BotChannelAccessRules.LiftBan(banRows);
        await db.SaveChangesAsync(ct);
        return false;
    }

    // Twitch may accept a topic and revoke it right after, so an accepted check is no proof yet.
    private static void ClearErrorUnlessBanned(EventSubSubscription row)
    {
        if (row.LastError != BotChannelAccessRules.BannedReason)
            row.LastError = null;
    }

    /// <summary>
    /// Takes a topic that Twitch refused for a disconnected channel out of the grant gate, which would hold it
    /// after a new sign-in that grants the same permissions again.
    /// </summary>
    private static async Task ParkRefusedRowAsync(
        IApplicationDbContext db,
        EventSubSubscription? row,
        CancellationToken ct
    )
    {
        if (row?.Status == "failed" && IsMissingAuthorizationMessage(row.LastError))
        {
            row.Status = "revoked";
            row.Enabled = false;
            row.LastError = BotChannelAccessRules.DisconnectedReason;
        }
        await db.SaveChangesAsync(ct);
    }

    private static Result<EventSubSubscriptionDto> NoPlatformBotIdentity() =>
        Result.Failure<EventSubSubscriptionDto>(
            "No platform bot identity for a platform-plane subscription.",
            "NOT_FOUND"
        );

    /// <summary>
    /// Brings a soft-deleted registry row back to a fresh <c>pending</c> state so the normal create path re-homes
    /// it. Everything that bound it to a dead Twitch subscription or session is dropped; the row keeps its Id.
    /// </summary>
    private static void ReviveRetiredRow(EventSubSubscription row)
    {
        // A ban outlives a suspended channel: the row comes back as the revoked topic it was.
        bool banned = row.LastError == BotChannelAccessRules.BannedReason;
        row.DeletedAt = null;
        row.DeletedBy = null;
        row.Status = banned ? "revoked" : "pending";
        row.Enabled = !banned;
        row.TwitchSubscriptionId = null;
        row.SessionId = null;
        row.ConduitId = null;
        row.ShardId = null;
        ClearErrorUnlessBanned(row);
    }

    /// <summary>Idempotent upsert of the registry row on (BroadcasterId, Provider, EventType, Version).</summary>
    private async Task<EventSubSubscription> UpsertRowAsync(
        IApplicationDbContext db,
        EventSubSubscription? row,
        Guid broadcasterId,
        string eventType,
        string version,
        IReadOnlyDictionary<string, string> condition,
        CancellationToken ct
    )
    {
        if (row is null)
        {
            row = new()
            {
                BroadcasterId = broadcasterId,
                Provider = "twitch",
                EventType = eventType,
                Version = version,
                Condition = new(condition),
                Transport = _transport.Kind.ToString().ToLowerInvariant(),
                Status = "pending",
                Enabled = true,
            };
            await db.EventSubSubscriptions.AddAsync(row, ct);
        }
        else
        {
            // Another account reads this chat now: the old subscription goes first, signed by its own owner,
            // or both accounts would deliver every line.
            if (
                row.Condition.TryGetValue("user_id", out string? reader)
                && reader != condition.GetValueOrDefault("user_id")
            )
                await RetireStaleSubscriptionAsync(db, row, ct);

            row.Enabled = true;
            row.Condition = new(condition);
        }

        await db.SaveChangesAsync(ct);
        return row;
    }

    public async Task<Result> UnsubscribeAsync(Guid subscriptionId, CancellationToken ct = default)
    {
        if (!MayOwnSubscriptions)
            return Result.Failure(StandbyMessage, "SERVICE_UNAVAILABLE");

        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        EventSubSubscription? row = await db.EventSubSubscriptions.FirstOrDefaultAsync(
            s => s.Id == subscriptionId,
            ct
        );
        if (row is null)
            return Result.Failure("EventSub subscription not found.", "NOT_FOUND");

        if (row.TwitchSubscriptionId is { } id)
        {
            Result deleted = await DeleteAtTwitchAsync(row, id, ct);
            if (deleted.IsFailure)
                return deleted;
        }

        string old = row.Status;
        row.Status = "revoked";
        row.Enabled = false;
        row.DeletedAt = _clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);

        await PublishStatusChangedAsync(row, old, "revoked", null, ct);
        return Result.Success();
    }

    public async Task<Result<PagedList<EventSubSubscriptionDto>>> GetSubscriptionsAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    )
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        IQueryable<EventSubSubscription> query = db
            .EventSubSubscriptions.AsNoTracking()
            .Where(s => s.BroadcasterId == broadcasterId)
            .OrderBy(s => s.EventType);

        int total = await query.CountAsync(ct);
        List<EventSubSubscription> rows = await query
            .Skip((pagination.Page - 1) * pagination.PageSize)
            .Take(pagination.PageSize)
            .ToListAsync(ct);

        return Result.Success(
            new PagedList<EventSubSubscriptionDto>(
                [.. rows.Select(ToDto)],
                pagination.Page,
                pagination.PageSize,
                total
            )
        );
    }

    public async Task<Result<EventSubReconcileReportDto>> ReconcileAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        if (!MayOwnSubscriptions)
            return StandbyRefusal<EventSubReconcileReportDto>();

        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        // The listing runs on the streamer's own token, which is dead: asking can only fail.
        if (await BotChannelAccessRules.IsDisconnectedAsync(db, broadcasterId, ct))
            return Result.Failure<EventSubReconcileReportDto>(
                DisconnectedMessage,
                TwitchErrorCodes.NoToken
            );

        Result<IReadOnlyList<TwitchSubscriptionResult>> listed =
            await _transport.ListSubscriptionsAsync(broadcasterId, ct);
        if (listed.IsFailure)
            return Result.Failure<EventSubReconcileReportDto>(
                listed.ErrorMessage!,
                listed.ErrorCode,
                listed.ErrorDetail
            );

        List<EventSubSubscription> registry = await db
            .EventSubSubscriptions.Where(s => s.BroadcasterId == broadcasterId)
            .ToListAsync(ct);

        // Conduit subscriptions belong to the app, so the broadcaster's token above never lists them.
        (List<TwitchSubscriptionResult> withConduit, bool conduitListed) =
            await AddConduitSubscriptionsAsync(
                scope.ServiceProvider,
                broadcasterId,
                listed.Value,
                ct
            );
        listed = Result.Success<IReadOnlyList<TwitchSubscriptionResult>>(withConduit);

        Dictionary<string, TwitchSubscriptionResult> liveById = listed
            .Value.Where(s => !string.IsNullOrEmpty(s.TwitchSubscriptionId))
            .GroupBy(s => s.TwitchSubscriptionId)
            .ToDictionary(g => g.Key, g => g.First());

        int repaired = 0;
        int unchanged = 0;
        int deleted = 0;
        List<string> errors = [];

        // Delete stale / orphan subscriptions this tenant owns at Twitch (attributed by TwitchSubscriptionId —
        // LIST doesn't return the condition, so we only ever delete ids in our own registry, never another
        // tenant's). "Stale" = a live sub on a dead session (SessionId set and != its OWNER's current session);
        // "orphan" = a live sub whose registry row is no longer desired (disabled / soft-deleted). Removing it
        // from the live set lets the re-create pass below re-home a still-desired stale row on the current
        // session. Each row's owner has its own session (bot vs broadcaster), so the "current" session is
        // per-owner.
        Dictionary<string, EventSubSubscription> registryById = registry
            .Where(r => r.TwitchSubscriptionId is not null)
            .ToDictionary(r => r.TwitchSubscriptionId!, r => r);
        foreach (TwitchSubscriptionResult live in listed.Value)
        {
            if (
                string.IsNullOrEmpty(live.TwitchSubscriptionId)
                || !registryById.TryGetValue(
                    live.TwitchSubscriptionId,
                    out EventSubSubscription? owned
                )
            )
                continue;

            string? currentSession = _transport.CurrentSessionId(OwnerKeyFor(owned));
            bool staleSession =
                !string.IsNullOrEmpty(live.SessionId)
                && currentSession is not null
                && live.SessionId != currentSession;
            // A conduit subscription on a conduit this deployment no longer uses (a replaced conduit, a
            // different client id) feeds nobody.
            bool staleConduit =
                live.ConduitId is not null
                && _conduits?.ConduitId is { } currentConduit
                && live.ConduitId != currentConduit;
            bool notDesired = !owned.Enabled || owned.DeletedAt.HasValue;
            if (!staleSession && !staleConduit && !notDesired)
                continue;

            Result del = (live.ConduitId is not null) switch
            {
                true => await _transport.DeleteConduitSubscriptionAsync(
                    live.TwitchSubscriptionId,
                    ct
                ),
                false => await _transport.DeleteSubscriptionAsync(
                    live.TwitchSubscriptionId,
                    DeleteOwnerFor(owned),
                    ct
                ),
            };
            if (del.IsFailure)
            {
                errors.Add($"delete {live.TwitchSubscriptionId}: {del.ErrorMessage}");
                continue;
            }

            deleted++;
            liveById.Remove(live.TwitchSubscriptionId);
        }

        // Repair status drift for rows Twitch still knows about.
        foreach (EventSubSubscription row in registry)
        {
            if (
                row.TwitchSubscriptionId is { } id
                && liveById.TryGetValue(id, out TwitchSubscriptionResult? live)
            )
            {
                string target = live.Status == "enabled" ? "enabled" : live.Status;
                if (row.Status != target)
                {
                    string old = row.Status;
                    row.Status = target;
                    repaired++;
                    await PublishStatusChangedAsync(row, old, target, null, ct);
                }
                else
                {
                    unchanged++;
                }
            }
        }

        // A row whose id the registry lost is re-bound from the listing before anything is re-created: its
        // subscription may still be live on the current session, and a create would only 409.
        ITwitchIdentityResolver resolver =
            scope.ServiceProvider.GetRequiredService<ITwitchIdentityResolver>();
        string? botTwitchUserId = await LoadBotTwitchUserIdAsync(db, broadcasterId, ct);
        string? conditionSubject =
            (
                (broadcasterId == Guid.Empty) switch
                {
                    true => null,
                    false => await resolver.GetTwitchChannelIdAsync(broadcasterId, ct),
                }
            ) ?? botTwitchUserId;

        // Re-create rows that are desired (Enabled) but Twitch no longer has.
        int created = 0;
        foreach (
            EventSubSubscription row in registry.Where(r => r is { Enabled: true, DeletedAt: null })
        )
        {
            bool liveExists = row.TwitchSubscriptionId is { } id && liveById.ContainsKey(id);
            if (liveExists)
                continue;

            // Twitch listed this conduit's subscriptions and this row's is not among them (removed at
            // Twitch without a revocation reaching us): forget it, or the subscribe below would adopt it.
            if (conduitListed && row.ConduitId is not null)
            {
                row.TwitchSubscriptionId = null;
                row.ConduitId = null;
                row.Status = "pending";
                await db.SaveChangesAsync(ct);
            }

            if (conditionSubject is not null)
            {
                TwitchSubscriptionResult? adoptable = FindLiveMatch(
                    listed.Value.Where(s => !registryById.ContainsKey(s.TwitchSubscriptionId)),
                    _conditionBuilder.GetWireType(row.EventType),
                    row.Version,
                    _conditionBuilder.BuildCondition(
                        row.EventType,
                        conditionSubject,
                        botTwitchUserId
                    ),
                    _transport.CurrentSessionId(OwnerKeyFor(row))
                );
                if (adoptable is not null)
                {
                    await AdoptLiveAsync(db, row, adoptable, row.Status, ct);
                    registryById[adoptable.TwitchSubscriptionId] = row;
                    repaired++;
                    continue;
                }
            }

            Result<EventSubSubscriptionDto> recreated = await SubscribeAsync(
                broadcasterId,
                row.EventType,
                ct
            );
            if (recreated.IsSuccess)
                created++;
            else
                errors.Add($"{row.EventType}: {recreated.ErrorMessage}");
        }

        await db.SaveChangesAsync(ct);
        return Result.Success(
            new EventSubReconcileReportDto(created, deleted, repaired, unchanged, errors)
        );
    }

    /// <summary>
    /// The subscription Twitch holds for this topic on the current session, listed under the broadcaster's own
    /// token, or null when there is none (or the listing failed — the caller then records the create failure).
    /// </summary>
    private async Task<TwitchSubscriptionResult?> FindLiveAtTwitchAsync(
        Guid broadcasterId,
        string wireType,
        string version,
        IReadOnlyDictionary<string, string> condition,
        string currentSessionId,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<TwitchSubscriptionResult>> listed =
            await _transport.ListSubscriptionsAsync(broadcasterId, ct);
        return listed.IsFailure switch
        {
            true => null,
            false => FindLiveMatch(listed.Value, wireType, version, condition, currentSessionId),
        };
    }

    /// <summary>
    /// The enabled subscription on the CURRENT session with the exact key a create 409s on (wire type +
    /// version + condition), or null. A same-key subscription on a dead session is not a match: Twitch drops
    /// it within a minute, and adopting it would only hand the row a second dead id.
    /// </summary>
    private static TwitchSubscriptionResult? FindLiveMatch(
        IEnumerable<TwitchSubscriptionResult> live,
        string wireType,
        string version,
        IReadOnlyDictionary<string, string> condition,
        string? currentSessionId
    ) =>
        (currentSessionId is null) switch
        {
            true => null,
            false => live.FirstOrDefault(s =>
                s.Status == "enabled"
                && s.SessionId == currentSessionId
                && s.Type == wireType
                && s.Version == version
                && s.Condition is not null
                && SameCondition(s.Condition, condition)
            ),
        };

    private static bool SameCondition(
        IReadOnlyDictionary<string, string> left,
        IReadOnlyDictionary<string, string> right
    ) =>
        left.Count == right.Count
        && left.All(pair =>
            right.TryGetValue(pair.Key, out string? value)
            && string.Equals(value, pair.Value, StringComparison.Ordinal)
        );

    /// <summary>
    /// Binds the row to the subscription Twitch already holds for it — no create, no 409 — on whichever
    /// transport Twitch reports it: a conduit when it names one, else a WebSocket session.
    /// </summary>
    private async Task AdoptLiveAsync(
        IApplicationDbContext db,
        EventSubSubscription row,
        TwitchSubscriptionResult live,
        string oldStatus,
        CancellationToken ct
    )
    {
        EventSubTransportKind kind = (live.ConduitId is null) switch
        {
            true => EventSubTransportKind.WebSocket,
            false => EventSubTransportKind.Conduit,
        };
        row.TwitchSubscriptionId = live.TwitchSubscriptionId;
        row.SessionId = live.SessionId;
        row.ConduitId = live.ConduitId;
        row.Transport = kind.ToString().ToLowerInvariant();
        row.Cost = live.Cost;
        row.Status = "enabled";
        ClearErrorUnlessBanned(row);
        await db.SaveChangesAsync(ct);

        if (oldStatus != row.Status)
            await PublishStatusChangedAsync(row, oldStatus, row.Status, null, ct);
    }

    /// <summary>
    /// Adds this broadcaster's conduit subscriptions to the live set reconcile compares against. A failed
    /// app-token listing degrades to the user-token set: conduit rows then take the adopt path, as before.
    /// </summary>
    private async Task<(
        List<TwitchSubscriptionResult> Live,
        bool ConduitListed
    )> AddConduitSubscriptionsAsync(
        IServiceProvider services,
        Guid broadcasterId,
        IReadOnlyList<TwitchSubscriptionResult> userListed,
        CancellationToken ct
    )
    {
        List<TwitchSubscriptionResult> live = [.. userListed];
        if (!_conduitMode)
            return (live, false);

        ITwitchIdentityResolver resolver = services.GetRequiredService<ITwitchIdentityResolver>();
        string? twitchId = await resolver.GetTwitchChannelIdAsync(broadcasterId, ct);
        if (twitchId is null)
            return (live, false);

        Result<IReadOnlyList<TwitchSubscriptionResult>> conduitListed =
            await _transport.ListConduitSubscriptionsAsync(twitchId, ct);
        if (conduitListed.IsFailure)
        {
            _logger.LogWarning(
                "EventSub reconcile: conduit subscriptions for {BroadcasterId} could not be listed: {Error}",
                broadcasterId,
                conduitListed.ErrorMessage
            );
            return (live, false);
        }

        live.AddRange(conduitListed.Value);
        return (live, true);
    }

    /// <summary>
    /// The registry's enabled-subscription count for one token owner's session, refreshed on that owner's
    /// last RECONNECT welcome (twitch-eventsub §7). 0 for an owner that has never welcomed (including a
    /// brand-new process, where the startup reconcile — not a welcome — subscribed the desired set).
    /// </summary>
    public int GetOwnerSubscriptionCount(string ownerKey) =>
        _subscriptionCountByOwner.GetValueOrDefault(ownerKey);

    public async Task<Result> ReconnectAsync(CancellationToken ct = default)
    {
        if (!MayOwnSubscriptions)
            return Result.Failure(StandbyMessage, "SERVICE_UNAVAILABLE");

        // A WebSocket session is per-OWNER (twitch-eventsub §3.3 — Twitch forbids different users' subs on one
        // session), so a full reconnect must re-open EVERY owner's session, not just the bot's default one.
        // Capture the known owner set BEFORE stopping: the WebSocket transport's StopAsync clears its session
        // dictionary, so KnownOwnerKeys would read empty if queried after. The bot owner is always included even
        // on a from-scratch start (its session backs chat-read for every channel); _welcomedOwners is unioned in
        // too as a belt-and-braces source (an owner that welcomed but whose transport-tracked session already
        // dropped before this reconnect still gets re-opened).
        HashSet<string> ownerKeys = [EventSubOwnerKeys.Bot, .. _transport.KnownOwnerKeys];
        lock (_welcomedLock)
            ownerKeys.UnionWith(_welcomedOwners);
        await DropDisconnectedOwnersAsync(ownerKeys, ct);

        await _transport.StopAsync(ct);

        List<string> failures = [];
        foreach (string ownerKey in ownerKeys)
        {
            Result<EventSubTransportHandle> reopened = await _transport.EnsureSessionAsync(
                ownerKey,
                ct
            );
            if (reopened.IsFailure)
                failures.Add($"{ownerKey}: {reopened.ErrorMessage}");
        }

        return (failures.Count == 0) switch
        {
            true => Result.Success(),
            false => Result.Failure(
                $"Failed to reopen {failures.Count} of {ownerKeys.Count} EventSub session(s).",
                "SERVICE_UNAVAILABLE",
                string.Join("; ", failures)
            ),
        };
    }

    // ── Internals ───────────────────────────────────────────────────────────

    // A session for a dead sign-in carries no topic; Twitch closes it after 10 s and the loop starts again.
    private async Task DropDisconnectedOwnersAsync(HashSet<string> ownerKeys, CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        foreach (string ownerKey in ownerKeys.ToList())
        {
            if (!await IsDisconnectedOwnerAsync(db, ownerKey, ct))
                continue;
            ownerKeys.Remove(ownerKey);
            ParkOwner(ownerKey);
        }
    }

    private EventSubTokenOwnerKind TokenOwnerFor(
        Guid broadcasterId,
        string eventType,
        IReadOnlyDictionary<string, string> condition
    ) =>
        BroadcasterOwns(broadcasterId, eventType, condition) switch
        {
            true => EventSubTokenOwnerKind.Broadcaster,
            false => EventSubTokenOwnerKind.Bot,
        };

    /// <summary>
    /// Whether the streamer's own token carries this topic: every authorized channel topic, and the chat-read
    /// set where the streamer reads their own chat.
    /// </summary>
    private bool BroadcasterOwns(
        Guid broadcasterId,
        string eventType,
        IReadOnlyDictionary<string, string> condition
    ) =>
        _conditionBuilder.RequiresBroadcasterToken(eventType)
        || (
            broadcasterId != Guid.Empty
            && condition.TryGetValue("user_id", out string? reader)
            && condition.TryGetValue("broadcaster_user_id", out string? channel)
            && reader == channel
        );

    /// <summary>
    /// The error code a failed topic is held under until its owner's grant set changes, or null when it may be
    /// POSTed to Twitch again.
    /// </summary>
    private async Task<string?> GrantGateHoldAsync(
        IApplicationDbContext db,
        EventSubSubscription row,
        EventSubTokenOwnerKind tokenOwner,
        CancellationToken ct
    )
    {
        // A topic that failed on a missing scope, or on Twitch's other terminal 403 ("subscription missing
        // proper authorization"), is NOT re-POSTed until the owner's grant actually changes: blind retries
        // hammer Twitch with guaranteed 403s every reconcile and flood the journal with no-op failed→failed
        // status events (this is what kept a dead session's welcome re-subscribing forever — twitch-eventsub
        // §7 hardening). The stored grant set (IntegrationConnection.Scopes) is kept truthful on every token
        // store/refresh, so the moment a re-grant lands the next reconcile passes this gate and the create
        // proceeds — self-healing, no manual retry needed.
        //
        // A named missing scope is checked precisely against the live grant set (self-heals the instant that
        // exact scope appears). The unnamed "missing proper authorization" failure names no scope, so it is
        // gated on a fingerprint of the whole grant set recorded at failure time instead — any re-grant
        // (add or remove) is enough to unblock a retry.
        //
        // An UNKNOWN grant set (no IntegrationConnection row at all) never blocks here — same as the named-scope
        // branch below — the create is left to attempt and fail on its own (typically NoToken), which is the
        // truthful failure for "not connected", not a fabricated scope gate.
        if (row.Status != "failed")
            return null;

        string? blockedScope = ExtractMissingScopeFromMessage(row.LastError);
        bool authorizationBlocked =
            blockedScope is null && IsMissingAuthorizationMessage(row.LastError);
        if (blockedScope is null && !authorizationBlocked)
            return null;

        List<string>? granted = await GetOwnerGrantedScopesAsync(
            db,
            row.BroadcasterId,
            tokenOwner,
            ct
        );

        // A named missing scope self-heals the instant that exact scope is granted. An unknown grant set
        // cannot prove it, so the create is left to attempt (typically NoToken, the truthful "not connected").
        if (blockedScope is not null)
        {
            if (granted is null)
                return null;
            return granted.Contains(blockedScope, StringComparer.OrdinalIgnoreCase) switch
            {
                true => null,
                false => TwitchErrorCodes.MissingScope,
            };
        }

        // An unnamed authorization refusal is remembered: it is retried when the owner's grant set changes, or
        // when the back-off ends. A beta topic is refused on every channel whatever the grants are, so only the
        // back-off applies. An unknown grant set cannot change, so it too waits out the back-off.
        if (BackOffEnded(row))
            return null;
        if (row.Version == EventSubTopicRules.BetaVersion || granted is null)
            return TwitchErrorCodes.Unauthorized;

        return GrantFingerprintMatches(
            ExtractAuthorizationGrantFingerprint(row.LastError),
            granted
        ) switch
        {
            true => TwitchErrorCodes.Unauthorized,
            false => null,
        };
    }

    // The refusal time is stamped into LastError ("[at:<unix seconds>]"); a row from before the stamp falls back
    // to its last update. The clock is the service clock so the back-off is testable without waiting.
    private bool BackOffEnded(EventSubSubscription row)
    {
        DateTimeOffset refusedAt =
            ExtractRefusalTime(row.LastError)
            ?? new DateTimeOffset(DateTime.SpecifyKind(row.UpdatedAt, DateTimeKind.Utc));
        return _clock.GetUtcNow() - refusedAt >= RefusalBackOff;
    }

    private static DateTimeOffset? ExtractRefusalTime(string? message)
    {
        if (message is null)
            return null;
        int start = message.IndexOf("[at:", StringComparison.Ordinal);
        if (start < 0)
            return null;
        int contentStart = start + "[at:".Length;
        int end = message.IndexOf(']', contentStart);
        return end > contentStart && long.TryParse(message[contentStart..end], out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
    }

    // A stored fingerprint is a short hash ("h:..."); a row from before the hash holds the raw scope list.
    private static bool GrantFingerprintMatches(string? recorded, List<string> granted) =>
        recorded is not null
        && string.Equals(
            recorded,
            recorded.StartsWith("h:", StringComparison.Ordinal) switch
            {
                true => GrantHash(granted),
                false => GrantFingerprint(granted),
            },
            StringComparison.Ordinal
        );

    // The stored form of a grant set: a bounded hash, so a long scope list can never overflow the 1000-char
    // LastError column and fail the very save that records the refusal.
    private static string GrantHash(List<string>? scopes) =>
        "h:"
        + Convert
            .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(GrantFingerprint(scopes))))[..16]
            .ToLowerInvariant();

    /// <summary>
    /// The WebSocket session bucket a topic rides: the broadcaster's own session for its authorized topics,
    /// the bot's shared session for the chats the shared bot reads. Mirrors the token that creates the sub.
    /// </summary>
    private string OwnerKeyFor(EventSubSubscription row) =>
        EventSubOwnerKeys.For(
            row.BroadcasterId,
            BroadcasterOwns(row.BroadcasterId, row.EventType, row.Condition)
        );

    /// <summary>
    /// The identity that must sign a DELETE for this subscription: the broadcaster for its own topics, the
    /// bot (<c>null</c>) for the chats the shared bot reads. Twitch scopes the delete to the calling token's
    /// user, so a broadcaster-owned subscription deleted with the bot token answers 404 "not yours" — which
    /// the transport's idempotent 404 rule then reports as success while the subscription survives. Mirrors
    /// <see cref="OwnerKeyFor"/> deliberately: the token that deletes must be the token that created.
    /// </summary>
    private Guid? DeleteOwnerFor(EventSubSubscription row) =>
        BroadcasterOwns(row.BroadcasterId, row.EventType, row.Condition) ? row.BroadcasterId : null;

    /// <summary>
    /// Deletes a registry row's live subscription with the identity that owns it: the app for a conduit
    /// subscription, the creating user (<see cref="DeleteOwnerFor"/>) for a WebSocket one.
    /// </summary>
    private Task<Result> DeleteAtTwitchAsync(
        EventSubSubscription row,
        string twitchSubscriptionId,
        CancellationToken ct
    ) =>
        (row.ConduitId is not null) switch
        {
            true => _transport.DeleteConduitSubscriptionAsync(twitchSubscriptionId, ct),
            false => _transport.DeleteSubscriptionAsync(
                twitchSubscriptionId,
                DeleteOwnerFor(row),
                ct
            ),
        };

    /// <summary>
    /// Deletes THIS owner's subscriptions still registered at Twitch under a DEAD WebSocket session before
    /// re-registering. After a full drop Twitch holds the old session's subs in a <c>websocket_disconnected</c>
    /// state for ~1 minute; since a create's 409-conflict key is (type + condition) — session-independent — those
    /// lingering subs would 409 every re-create on the new session and strand this owner's topics. Driven off our
    /// OWN registry (never another owner's rows, never another live session): the owner's rows whose
    /// <c>SessionId</c> is set and differs from the current one are the dead-session orphans.
    /// <para>
    /// Never runs for a <c>session_reconnect</c> handoff: Twitch migrates those subscriptions itself, so the
    /// handoff welcome only moves the rows to the new session id (<see cref="RehomeHandedOffSubsAsync"/>).
    /// </para>
    /// </summary>
    private async Task CleanupOwnerStaleSubsAsync(
        string ownerKey,
        string currentSessionId,
        CancellationToken ct
    )
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.AsNoTracking()
            .Where(s =>
                s.Enabled
                && s.DeletedAt == null
                && s.TwitchSubscriptionId != null
                && s.SessionId != null
                && s.SessionId != currentSessionId
            )
            .ToListAsync(ct);

        int deleted = 0;
        foreach (EventSubSubscription row in rows)
        {
            if (OwnerKeyFor(row) != ownerKey)
                continue;

            string deadSessionId = row.SessionId!;
            await _transport.DeleteSubscriptionAsync(
                row.TwitchSubscriptionId!,
                DeleteOwnerFor(row),
                ct
            );

            // Forget the dead session's handle — whether Twitch deleted it or reported it already gone, it is
            // not ours any more (leaving it set replayed the identical delete set on every reconnect). It is a
            // compare-and-clear on the DEAD session id, never a save of the entity read above: while the
            // delete was in flight the reconcile tick may have re-created this topic on the NEW session, and
            // saving the stale entity overwrote that fresh id — the row then sat `pending` with no id while
            // the subscription was live, and every later create 409'd, forever.
            await db
                .EventSubSubscriptions.Where(s => s.Id == row.Id && s.SessionId == deadSessionId)
                .ExecuteUpdateAsync(
                    set =>
                        set.SetProperty(s => s.TwitchSubscriptionId, (string?)null)
                            .SetProperty(s => s.SessionId, (string?)null),
                    ct
                );
            deleted++;
        }

        if (deleted > 0)
        {
            _logger.LogInformation(
                "EventSub: deleted {Count} stale-session subscription(s) for owner {Owner} before re-registering on {SessionId}",
                deleted,
                ownerKey,
                currentSessionId
            );
        }
    }

    /// <summary>
    /// Points this owner's rows that lived on the handed-off session at the new session id. No Twitch call:
    /// the subscriptions already moved; only our record of where they live must follow, or the adopt check in
    /// <see cref="SubscribeAsync"/> and the next stale-session cleanup would treat them as dead.
    /// </summary>
    private async Task RehomeHandedOffSubsAsync(
        string ownerKey,
        string handoffFromSessionId,
        string currentSessionId,
        CancellationToken ct
    )
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.Where(s =>
                s.DeletedAt == null && s.SessionId == handoffFromSessionId
            )
            .ToListAsync(ct);

        int moved = 0;
        foreach (EventSubSubscription row in rows)
        {
            if (OwnerKeyFor(row) != ownerKey)
                continue;
            row.SessionId = currentSessionId;
            moved++;
        }

        if (moved > 0)
            await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Re-registers the enabled registry subscriptions that belong to <paramref name="ownerKey"/> against its
    /// fresh session (post-welcome): the bot owner re-homes every channel's chat-read topics; a broadcaster owner
    /// re-homes that channel's authorized topics. Returns the count that ended up enabled.
    /// </summary>
    private async Task<int> ReRegisterOwnerAsync(string ownerKey, CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.Where(s => s.Enabled && s.DeletedAt == null)
            .Select(s => new EventSubSubscription
            {
                BroadcasterId = s.BroadcasterId,
                EventType = s.EventType,
                Condition = s.Condition,
            })
            .ToListAsync(ct);

        // Keep only this owner's slice, cost-0 (chat-read) first so chat lands ahead of the cost-1 burn.
        List<(Guid Tenant, string EventType)> owned =
        [
            .. rows.Where(r => OwnerKeyFor(r) == ownerKey)
                .OrderByDescending(r => EventSubConditionBuilder.IsCost0Topic(r.EventType))
                .Select(r => (r.BroadcasterId, r.EventType)),
        ];

        int enabled = 0;
        foreach ((Guid tenant, string eventType) in owned)
        {
            Result<EventSubSubscriptionDto> result = await SubscribeAsync(tenant, eventType, ct);
            if (result.IsSuccess)
                enabled++;
        }

        return enabled;
    }

    /// <summary>
    /// Sweeps every broadcaster owned by <paramref name="ownerKey"/> for what its dropped session missed
    /// (twitch-eventsub §7). Only broadcasters with a recorded <see cref="_lastEventAtByTenant"/> watermark are
    /// swept — no watermark means no reliable gap start, so that tenant is skipped rather than guessing a
    /// window. A single broadcaster's backfill failure is logged and never blocks the others.
    /// </summary>
    private async Task BackfillOwnerGapAsync(string ownerKey, CancellationToken ct)
    {
        await using AsyncServiceScope scope = _scopeFactory.CreateAsyncScope();
        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        List<EventSubSubscription> rows = await db
            .EventSubSubscriptions.Where(s => s.Enabled && s.DeletedAt == null)
            .Select(s => new EventSubSubscription
            {
                BroadcasterId = s.BroadcasterId,
                EventType = s.EventType,
                Condition = s.Condition,
            })
            .ToListAsync(ct);

        List<Guid> tenants =
        [
            .. rows.Where(r => OwnerKeyFor(r) == ownerKey).Select(r => r.BroadcasterId).Distinct(),
        ];

        IEventSubGapBackfillService backfill =
            scope.ServiceProvider.GetRequiredService<IEventSubGapBackfillService>();
        DateTimeOffset now = _clock.GetUtcNow();

        foreach (Guid tenant in tenants)
        {
            if (!_lastEventAtByTenant.TryGetValue(tenant, out DateTimeOffset gapStart))
                continue;

            Result<int> result = await backfill.BackfillGapAsync(tenant, gapStart, now, ct);
            if (result.IsFailure)
                _logger.LogWarning(
                    "EventSub gap backfill failed for {BroadcasterId}: {Error}",
                    tenant,
                    result.ErrorMessage
                );
        }
    }

    private Task PublishStatusChangedAsync(
        EventSubSubscription row,
        string oldStatus,
        string newStatus,
        string? error,
        CancellationToken ct
    ) =>
        _eventBus.PublishAsync(
            new EventSubSubscriptionStatusChangedEvent
            {
                BroadcasterId = row.BroadcasterId,
                SubscriptionId = row.Id,
                EventType = row.EventType,
                OldStatus = oldStatus,
                NewStatus = newStatus,
                Error = error,
                OccurredAt = _clock.GetUtcNow(),
            },
            ct
        );

    /// <summary>
    /// The granted scope set of the token this topic would ride — the broadcaster's own Twitch connection,
    /// or the bot's (the channel's dedicated bot if connected, else the shared/global bot). Null when no
    /// connection row exists (unknown → the caller falls through to the create, the pre-gate never blocks
    /// on missing knowledge).
    /// </summary>
    // TwitchTokenResolver's failure text for a broadcaster that never connected Twitch.
    private const string NoTokenMessage = "No Twitch token for this broadcaster.";

    // True when the topic needs the broadcaster's own token and the broadcaster has no Twitch connection.
    private static async Task<bool> LacksBroadcasterTokenAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        EventSubTokenOwnerKind tokenOwner,
        CancellationToken ct
    ) =>
        tokenOwner == EventSubTokenOwnerKind.Broadcaster
        && !await db.IntegrationConnections.AnyAsync(
            c => c.Provider == "twitch" && c.BroadcasterId == broadcasterId,
            ct
        );

    private static async Task<List<string>?> GetOwnerGrantedScopesAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        EventSubTokenOwnerKind tokenOwner,
        CancellationToken ct
    )
    {
        if (tokenOwner == EventSubTokenOwnerKind.Broadcaster)
            return await db
                .IntegrationConnections.Where(c =>
                    c.Provider == "twitch" && c.BroadcasterId == broadcasterId
                )
                .Select(c => c.Scopes)
                .FirstOrDefaultAsync(ct);

        List<string>? channelBot = await db
            .IntegrationConnections.Where(c =>
                c.Provider == "twitch_bot" && c.BroadcasterId == broadcasterId
            )
            .Select(c => c.Scopes)
            .FirstOrDefaultAsync(ct);
        return channelBot
            ?? await db
                .IntegrationConnections.Where(c =>
                    c.Provider == "twitch_bot" && c.BroadcasterId == null
                )
                .Select(c => c.Scopes)
                .FirstOrDefaultAsync(ct);
    }

    // Twitch's 403 body for a missing scope is {"error":"Forbidden","status":403,"message":"Missing required
    // scope channel:read:hype_train"} — but TwitchHelixTransport.SafeReadBodyAsync already reduces that to the
    // plain "message" text before it ever reaches here (created.ErrorDetail IS the message, not the envelope),
    // so parsing errorDetail as JSON here always threw JsonException and silently returned null — the pre-create
    // scope gate below never actually fired. Treat errorDetail as the plain message first; only fall back to a
    // JSON parse in case a future transport passes the raw envelope through unreduced.
    private static string? ExtractMissingScope(string? errorDetail)
    {
        if (string.IsNullOrWhiteSpace(errorDetail))
            return null;

        string? fromPlainText = ExtractMissingScopeFromMessage(errorDetail);
        if (fromPlainText is not null)
            return fromPlainText;

        try
        {
            JsonDocument doc = JsonDocument.Parse(errorDetail);
            if (doc.RootElement.TryGetProperty("message", out JsonElement msg))
                return ExtractMissingScopeFromMessage(msg.GetString());
        }
        catch (JsonException)
        {
            // not a JSON body either — genuinely not a missing-scope failure
        }
        return null;
    }

    // The stored-LastError twin of ExtractMissingScope: parses the plain "Missing required scope <scope>"
    // message the failure path persists, so the pre-create gate can recover the blocking scope.
    private static string? ExtractMissingScopeFromMessage(string? message)
    {
        if (
            message is null
            || !message.StartsWith("Missing required scope ", StringComparison.OrdinalIgnoreCase)
        )
            return null;
        return message["Missing required scope ".Length..].Trim();
    }

    // Twitch's other terminal 403 for a create: no named scope, just "subscription missing proper
    // authorization" — happens when the token itself lost the grant Twitch expects for the subscription type,
    // not a single identifiable scope.
    private static bool IsMissingAuthorizationMessage(string? message) =>
        message is not null
        && message.Contains("missing proper authorization", StringComparison.OrdinalIgnoreCase);

    // A stable, order-independent fingerprint of a grant set — used to tell "the owner re-granted since this
    // authorization failure was recorded" apart from "still the same grants, don't re-POST yet". "unknown" is
    // reserved for a null grant set so it is never confused with a real (possibly empty) scope list.
    private static string GrantFingerprint(List<string>? scopes) =>
        (scopes is null) switch
        {
            true => "unknown",
            false => string.Join(
                ',',
                scopes.Select(s => s.ToLowerInvariant()).OrderBy(s => s, StringComparer.Ordinal)
            ),
        };

    // Recovers the fingerprint embedded in an authorization-failure LastError by ExtractMissingScope's sibling
    // write path above ("... [grants:<fingerprint>]"), so the pre-create gate can compare it to the live grant
    // set without re-deriving the message text.
    private static string? ExtractAuthorizationGrantFingerprint(string? message)
    {
        if (message is null)
            return null;
        int start = message.IndexOf("[grants:", StringComparison.Ordinal);
        if (start < 0)
            return null;
        int contentStart = start + "[grants:".Length;
        int end = message.IndexOf(']', contentStart);
        return end < 0 ? null : message[contentStart..end];
    }

    private static EventSubSubscriptionDto ToDto(EventSubSubscription row) =>
        new(
            row.Id,
            row.EventType,
            row.Version,
            row.Transport,
            row.Status,
            row.Enabled,
            row.Cost,
            row.TwitchSubscriptionId,
            row.LastError,
            row.ExpiresAt,
            row.CreatedAt
        );
}
