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
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Common.Interfaces;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Music.Playback;
using NomNomzBot.Infrastructure.Platform;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.BackgroundServices;

/// <summary>
/// Polls every channel with a connected music integration for playback state and publishes
/// <see cref="PlaybackStateChangedEvent"/> whenever the state actually changed, so the dashboard's music panel
/// (<c>PlaybackStateBroadcastHandler</c> → hub <c>MusicStateChanged</c>) and the overlay now-playing widget
/// (<c>WidgetNowPlayingHandler</c>) stop being pull-only/stale. Mutation-path actions (play/pause/skip/
/// play-context, <see cref="NomNomzBot.Infrastructure.Music.MusicService"/>) already publish the same event the
/// instant they succeed — this poller exists for state changes the bot didn't cause: Spotify controlled from the
/// streamer's own phone/desktop app, a track ending naturally, or a manual seek.
///
/// <para>
/// <b>Cadence — 1s while it matters, 60s while it doesn't.</b> A channel is polled at the flat 1s cadence
/// (<see cref="PollInterval"/> — "no more than 1 second of drift from the real Spotify state", owner
/// requirement) exactly while it is live OR at least one consumer is actually connected and watching: a
/// dashboard music panel subscribed to the <c>music</c> push class (<c>DashboardHub</c>), an overlay
/// now-playing widget (<c>OverlayHub</c>), or a Stream Deck/Automation API client subscribed to
/// <c>song.changed</c> (<c>AutomationStreamCoordinator</c>) — see <see cref="IChannelRegistry.HasMusicDemand"/>,
/// updated directly by each of those (all three already sit outward of this Infrastructure-layer poller in
/// Clean Architecture's dependency order, so none of them need a new seam to update the SAME Domain-level
/// registry this poller already reads for <see cref="ChannelContext.IsLive"/>). Otherwise it coasts at
/// <see cref="IdlePollInterval"/> — still catches an out-of-band change (phone, another app) within a minute,
/// without spending the shared Spotify budget on a channel nobody is watching. The Spotify budget itself
/// remains enforced once, centrally, at the HTTP layer
/// (<see cref="Platform.Resilience.ResiliencePolicies.AddSpotifyResilienceHandler"/>), split into a poll
/// partition and an interactive (user-triggered) partition so a busy poller can never starve a real pause/
/// skip/search — this poller tags every call it makes as background (<c>isBackgroundPoll: true</c>) so it
/// only ever draws from its own partition. Per-channel failures back off further below so a struggling
/// channel doesn't hammer a dead token every second.
/// </para>
///
/// <para>
/// <b>State-change detection.</b> Per channel, in memory only (no DB writes — rail requirement): a track change,
/// a play/pause flip, or a "seek" (observed progress diverging from elapsed-time-implied progress by more than
/// <see cref="SeekDriftToleranceMs"/> while track + play state are otherwise unchanged) triggers a publish. The
/// very first observation of a channel always publishes once, establishing the dashboard's baseline instead of
/// waiting for the next real change. A provider reporting "nothing playing" (no active device) only counts as a
/// real stop after <see cref="NullConfirmationTicks"/> consecutive ticks agree — see its own doc comment.
/// </para>
///
/// <para>
/// <b>Resilience.</b> Each channel is polled independently inside its own try/catch — one channel's exception
/// (expired token, transient 429, etc.) never stops the others or crashes the loop. A channel that just failed is
/// skipped (silently — no logspam) until a capped exponential backoff window elapses, then retried.
/// </para>
/// </summary>
public sealed partial class MusicStatePollingService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan BackoffBase = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BackoffCap = TimeSpan.FromMinutes(5);

    // The bare-minimum cadence for a channel nobody is watching right now: offline AND no dashboard music
    // panel / overlay now-playing widget / Stream Deck song.changed subscriber currently connected
    // (IChannelRegistry.HasMusicDemand). Still catches a state change from outside the bot (phone, another
    // app) within a minute, without holding the full 1s-per-channel Spotify budget for a channel with nobody
    // to show the answer to — see ResiliencePolicies.AddSpotifyResilienceHandler for the budget this frees.
    private static readonly TimeSpan IdlePollInterval = TimeSpan.FromSeconds(60);

    // The cadence for a WATCHED channel whose player is not actually playing anything. Being watched is not the
    // same as having something to report: a live channel with the music paused answered 204 "nothing playing" on
    // every one of its 1s ticks, and that is where the Spotify budget went — 2348 of 3776 calls in one 30-minute
    // run (62%) returned 204, while 948 (25%) came back 429 because of the volume (measured on the deployed box
    // 2026-09-21). Spotify's limit is per-app, so on the hosted profile every channel's idle polling is spent
    // out of the SAME budget a playing channel needs. Polling a silent player five times slower costs at most
    // this long to notice playback starting, and hands that budget back to the channels actually playing.
    private static readonly TimeSpan QuietPollInterval = TimeSpan.FromSeconds(5);

    // The cadence for a channel that IS playing. Progress between polls is a straight line the clients
    // interpolate themselves, so a poll every second only re-confirmed what the last one implied, and it
    // cost 30 calls per Spotify 30-second window per channel out of a per-app budget: one live channel
    // (2026-10-05) earned a 2h18m Retry-After from the poll alone. The poll at the predicted track end
    // (PredictedTrackEnd) keeps the "no more than 1 second of drift" promise for a natural track change;
    // this safety poll catches a pause, skip or seek made outside the bot within five seconds.
    private static readonly TimeSpan PlayingSafetyPollInterval = TimeSpan.FromSeconds(5);

    // A "seek" is flagged when observed progress diverges from the time-elapsed-implied progress by more than
    // this, while track + play state are otherwise unchanged. At a 1s poll interval this only needs to absorb
    // ordinary network/scheduling jitter between ticks, not multi-second slack — a genuine seek is still many
    // times larger than this.
    internal const int SeekDriftToleranceMs = 750;

    // A provider returning "nothing playing" (Spotify: 204/NO_ACTIVE_DEVICE) is not always a real stop — some
    // Spotify Connect playback targets (smart TVs in particular) drop their device-presence heartbeat for a tick
    // or two while genuinely still playing. Treating the FIRST such null as an authoritative stop published a
    // real is-playing:false, then the very next tick published is-playing:true again the moment the target's
    // heartbeat came back — the overlay widget saw this as isPlaying flapping and its progress bar snapping to 0
    // and back. Requiring the null to repeat for this many consecutive ticks before it counts as a real stop
    // absorbs a one-tick blip; a genuine pause/stop is still reflected within a couple of seconds.
    internal const int NullConfirmationTicks = 2;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEventBus _eventBus;
    private readonly TimeProvider _timeProvider;
    private readonly IChannelRegistry _channelRegistry;
    private readonly IEngineFeed _engineFeed;
    private readonly DetachedWork _detached;
    private readonly ILogger<MusicStatePollingService> _logger;

    private readonly ConcurrentDictionary<Guid, ChannelPlaybackSnapshot> _lastState = new();
    private readonly ConcurrentDictionary<Guid, ChannelBackoff> _backoff = new();
    private readonly ConcurrentDictionary<Guid, int> _consecutiveNullPolls = new();
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastPolledAt = new();

    public MusicStatePollingService(
        IServiceScopeFactory scopeFactory,
        IEventBus eventBus,
        TimeProvider timeProvider,
        IChannelRegistry channelRegistry,
        IEngineFeed engineFeed,
        DetachedWork detached,
        ILogger<MusicStatePollingService> logger
    )
    {
        _detached = detached;
        _engineFeed = engineFeed;
        _scopeFactory = scopeFactory;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
        _channelRegistry = channelRegistry;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "MusicStatePollingService starting ({FastSeconds}s safety poll while playing, {IdleSeconds}s otherwise).",
            PlayingSafetyPollInterval.TotalSeconds,
            IdlePollInterval.TotalSeconds
        );

        using PeriodicTimer timer = new(PollInterval, _timeProvider);
        // Only ONE outstanding WaitForNextTickAsync is allowed at a time, so the pending tick is held across
        // iterations: when a realtime nudge wins the race the tick stays armed rather than being re-requested.
        Task<bool> tick = timer.WaitForNextTickAsync(stoppingToken).AsTask();

        while (true)
        {
            try
            {
                await PollAllChannelsOnceAsync(stoppingToken);
            }
            // Filter on the STOPPING TOKEN, not on the exception type. `ex is not
            // OperationCanceledException` looks like "let shutdown through", but TaskCanceledException
            // DERIVES from OperationCanceledException — and HttpClient raises exactly that on its 100s
            // timeout. So a single slow Spotify call escaped this catch, and with
            // BackgroundServiceExceptionBehavior.StopHost that took the WHOLE BOT down: 5 crash-loop
            // restarts and a 502 dashboard on 2026-08-25. Only a genuinely cancelled stoppingToken
            // means "we are shutting down"; everything else is a tick failure to log and survive.
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                _logger.LogError(ex, "MusicStatePollingService: tick failed");
            }

            // The timer returns false only when it is disposed or the token fired — either way, stop.
            bool ticked;
            try
            {
                ticked = await tick;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            if (!ticked)
                return;

            tick = timer.WaitForNextTickAsync(stoppingToken).AsTask();
        }
    }

    /// <summary>
    /// Runs one full poll pass over every channel with a connected music integration. Internal (not private) so
    /// tests can drive discrete ticks directly instead of waiting on the real <see cref="PeriodicTimer"/>.
    /// </summary>
    internal async Task PollAllChannelsOnceAsync(CancellationToken cancellationToken)
    {
        using IServiceScope scope = _scopeFactory.CreateScope();

        // Blue/green overlap: only the ACTIVE instance hands the next request to the player. A standby (or an
        // instance that has already handed over while it drains) skipping the tick is what stops the same
        // song request being handed over twice by two instances.
        IActiveInstanceGate? instanceGate = scope.ServiceProvider.GetService<IActiveInstanceGate>();
        if (instanceGate is { IsActiveInstance: false })
            return;

        IApplicationDbContext db =
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        IMusicService musicService = scope.ServiceProvider.GetRequiredService<IMusicService>();
        IPlaybackInputSink playback =
            scope.ServiceProvider.GetRequiredService<IPlaybackInputSink>();
        IPlaybackStateReader? playbackState =
            scope.ServiceProvider.GetService<IPlaybackStateReader>();
        List<IMusicProvider> providers = [.. scope.ServiceProvider.GetServices<IMusicProvider>()];
        List<string> providerKeys = [.. providers.Select(p => p.Provider)];
        ISongRequestQueueStore? queues = scope.ServiceProvider.GetService<ISongRequestQueueStore>();
        IPlayOnceResumeTracker? resume = scope.ServiceProvider.GetService<IPlayOnceResumeTracker>();

        List<Guid> channelIds = await LoadConnectedChannelsAsync(
            db,
            providerKeys,
            cancellationToken
        );
        await AddKeylessChannelsWithWaitingRequestsAsync(
            channelIds,
            providers,
            queues,
            cancellationToken
        );
        // The player of a streamer is polled once, on their main channel.
        channelIds = await ConfigOwner.OnlyMainChannelsAsync(db, channelIds, cancellationToken);
        if (channelIds.Count == 0)
            return;

        DateTimeOffset now = _timeProvider.GetUtcNow();

        foreach (Guid channelId in channelIds)
        {
            if (cancellationToken.IsCancellationRequested)
                break;

            if (
                _backoff.TryGetValue(channelId, out ChannelBackoff? backoff)
                && now < backoff.NextEligiblePollAt
            )
                continue; // Still cooling down after a recent failure — skip silently, no logspam.

            // Cooling after a provider rate-limited this channel (IMusicProvider.TryGetCoolingUntil): skip
            // the call outright, and skip the recovery handover too — both would just draw another call the
            // provider is already refusing. Deliberately NOT routed through ProcessChannelStateAsync/
            // RecordFailure: a 429 is not "nothing playing" (must never publish IsPlaying=false) and not a
            // provider error to back off on top of (the provider's own Retry-After already IS the backoff).
            // _lastPolledAt is intentionally left untouched so polling resumes at the channel's normal
            // cadence — not a fresh full cadence wait — the instant the cooldown clears.
            if (
                providers.Any(p =>
                    p.TryGetCoolingUntil(channelId, out DateTimeOffset until) && until > now
                )
            )
                continue;

            await TryPrepareForecastAsync(
                channelId,
                now,
                providers,
                queues,
                resume,
                cancellationToken
            );

            if (!IsPollDue(channelId, now))
                continue; // Not due at this channel's own cadence — see CadenceFor.

            _lastPolledAt[channelId] = now;

            try
            {
                NowPlaying? nowPlaying = await musicService.GetNowPlayingAsync(
                    channelId.ToString(),
                    cancellationToken,
                    isBackgroundPoll: true
                );
                _backoff.TryRemove(channelId, out _);
                // A request plays on another engine: the overlay gets the song that is heard, with its
                // requester, from the same reader read the Stream Deck uses.
                NowPlaying? heard = WaitsBehindAnotherEngine(
                    playbackState?.StateOf(channelId),
                    nowPlaying
                ) switch
                {
                    true => await musicService.GetNowPlayingAsync(
                        channelId.ToString(),
                        cancellationToken
                    ),
                    false => null,
                };
                await ProcessChannelStateAsync(
                    channelId,
                    nowPlaying,
                    heard,
                    now,
                    playbackState,
                    cancellationToken
                );

                // Recovery tick for a stuck song-request queue. SongRequestQueueReconciler advances the
                // queue off playback CHANGES, but a handover that could not land — the streamer's player
                // was closed, the token had died, a transient provider error — leaves requests waiting
                // with nothing in flight, and a paused or unchanging player publishes no further change
                // to wake the reconciler. Asking here every tick means the queue resumes by itself the
                // moment playback is possible again, instead of waiting for a viewer to request another
                // song. The tick tells the playback director a request is waiting; the director ignores
                // it while a track is starting or playing and starts the head when it is idle.
                await playback.SendAsync(channelId, new RequestAdded(), cancellationToken);
            }
            // Same reasoning as the tick catch above, and it matters twice over here: a provider
            // HttpClient timeout surfaces as TaskCanceledException, so the old type filter let ONE
            // channel's slow Spotify call abort the sweep for every OTHER channel on that tick.
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                RecordFailure(channelId, now, ex);
            }
        }
    }

    public override void Dispose()
    {
        DisposeForecastTimers();
        base.Dispose();
    }

    /// <summary>Whether this channel's own cadence has elapsed since it was last polled.</summary>
    private bool IsPollDue(Guid channelId, DateTimeOffset now)
    {
        TimeSpan cadence = CadenceFor(channelId);
        if (
            cadence <= PollInterval
            || !_lastPolledAt.TryGetValue(channelId, out DateTimeOffset lastPolled)
        )
            return true;
        if (now - lastPolled >= cadence)
            return true;

        // A natural track change lands on the tick the last observation predicts it, not up to a whole
        // safety interval later — the one moment the overlay and the song-request queue must not miss.
        DateTimeOffset? predictedEnd = PredictedTrackEnd(channelId);
        return predictedEnd is { } end && end > lastPolled && now >= end;
    }

    /// <summary>When the playing track ends if nobody touches the player: last observed progress run forward
    /// from the moment it was observed. <c>null</c> when the channel is not playing or the duration is unknown.</summary>
    private DateTimeOffset? PredictedTrackEnd(Guid channelId)
    {
        if (
            !_lastState.TryGetValue(channelId, out ChannelPlaybackSnapshot? last)
            || !last.IsPlaying
            || last.DurationMs <= 0
        )
            return null;
        return last.ObservedAt + TimeSpan.FromMilliseconds(last.DurationMs - last.ProgressMs);
    }

    /// <summary>
    /// How often to poll this channel, by how much its answer is worth right now. Full <see cref="PollInterval"/>
    /// speed is reserved for a channel that is BOTH watched — live, or a dashboard music panel / overlay
    /// now-playing widget / Stream Deck song.changed subscriber connected
    /// (<see cref="IChannelRegistry.HasMusicDemand"/>) — AND actually playing something. Watched but silent drops
    /// to <see cref="QuietPollInterval"/>, unwatched to <see cref="IdlePollInterval"/>. A channel the registry has
    /// not seen yet sits at the quiet cadence: fast enough to pick up its first observation promptly, without an
    /// unknown channel holding a full 1s-per-tick share of the app-wide Spotify budget indefinitely.
    /// </summary>
    private TimeSpan CadenceFor(Guid channelId)
    {
        ChannelContext? ctx = _channelRegistry.Get(channelId);
        if (ctx is null)
            return QuietPollInterval;
        if (ctx is { IsLive: false, HasMusicDemand: false } && !IsUsedOnLinkedChannel(channelId))
            return IdlePollInterval;
        return IsActivelyPlaying(channelId) ? PlayingSafetyPollInterval : QuietPollInterval;
    }

    /// <summary>Whether a linked channel (Kick, YouTube) of this streamer is live or watched.</summary>
    private bool IsUsedOnLinkedChannel(Guid channelId) =>
        _channelRegistry
            .GetAll()
            .Any(channel =>
                channel.ConfigBroadcasterId == channelId
                && channel is { IsLive: true } or { HasMusicDemand: true }
            );

    /// <summary>Whether the last observation for this channel had the player actually playing.</summary>
    private bool IsActivelyPlaying(Guid channelId) =>
        _lastState.TryGetValue(channelId, out ChannelPlaybackSnapshot? last) && last.IsPlaying;

    /// <summary>Every channel with an enabled, token-bearing connection to a <b>registered music provider</b>
    /// — the same connected-names ∩ registered-provider-keys eligibility
    /// <see cref="NomNomzBot.Infrastructure.Music.MusicService"/> applies when resolving the active provider,
    /// so "connected" means the same thing here as it does everywhere else in the product (and a newly
    /// registered provider is picked up without touching this poller).</summary>
    private static async Task<List<Guid>> LoadConnectedChannelsAsync(
        IApplicationDbContext db,
        List<string> providerKeys,
        CancellationToken cancellationToken
    ) =>
        await db
            .IntegrationConnections.Where(c =>
                c.BroadcasterId != null
                && providerKeys.Contains(c.Provider)
                // Status-aware: the canonical connection decides who is genuinely still connected. The
                // legacy Services mirror keeps its AccessToken after the connection is flipped to
                // needs_reauth or revoked, so reading it alone re-polled dead credentials once per second
                // (the 401 storm).
                && c.DeletedAt == null
                && c.Status == AuthEnums.IntegrationStatus.Connected
                // Tokens live in the vault (S036c-b), so a connection with no Services row (YouTube) is
                // connected. When the legacy mirror row exists, it must still be enabled and token-bearing.
                && (
                    !db.Services.Any(s =>
                        s.BroadcasterId == c.BroadcasterId && s.Name == c.Provider
                    )
                    || db.Services.Any(s =>
                        s.BroadcasterId == c.BroadcasterId
                        && s.Name == c.Provider
                        && s.Enabled
                        && s.AccessToken != null
                    )
                )
            )
            .Select(c => c.BroadcasterId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);

    /// <summary>
    /// A provider that works without a connection (YouTube on the app-level API key) leaves its channels out of
    /// <see cref="LoadConnectedChannelsAsync"/> — there is no connection row to find. Without this, a request
    /// that could not be handed over (the Audio widget was closed) is never retried by the recovery tick and
    /// that channel's queue stalls. Adds every channel with a waiting request while such a provider is registered.
    /// </summary>
    private static async Task AddKeylessChannelsWithWaitingRequestsAsync(
        List<Guid> channelIds,
        List<IMusicProvider> providers,
        ISongRequestQueueStore? queues,
        CancellationToken cancellationToken
    )
    {
        if (queues is null)
            return;

        bool anyKeyless = false;
        foreach (IMusicProvider provider in providers)
            anyKeyless |= await provider.WorksWithoutConnectionAsync(cancellationToken);
        if (!anyKeyless)
            return;

        foreach (string waiting in queues.ChannelsWithWaitingRequests())
        {
            if (Guid.TryParse(waiting, out Guid channelId) && !channelIds.Contains(channelId))
                channelIds.Add(channelId);
        }
    }

    /// <summary>
    /// Gives a confirmed poll result to the Spotify engine, which turns it into reports and track ends for the
    /// playback director. A result from another provider is not Spotify's to observe. Returns whether the
    /// engine got it. A failure here is logged and never counts as a failed poll.
    /// </summary>
    private async Task<bool> FeedSpotifyEngineAsync(
        Guid channelId,
        NowPlaying? nowPlaying,
        CancellationToken cancellationToken
    )
    {
        if (nowPlaying is not null && !IsPolledSpotifyTrack(nowPlaying))
            return false;

        try
        {
            await _engineFeed.ObservePollAsync(
                channelId,
                nowPlaying is null ? null : ToTrackInfo(nowPlaying),
                cancellationToken
            );

            return true;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(
                ex,
                "Feeding the Spotify engine failed for channel {ChannelId}.",
                channelId
            );

            return false;
        }
    }

    private static bool WaitsBehindAnotherEngine(PlaybackState? state, NowPlaying? polled) =>
        polled is not null
        && state
            is {
                Kind: PlaybackStateKind.Playing or PlaybackStateKind.PausedByOwner,
                Item: { } playing
            }
        && playing.Engine != EngineKinds.ForTrack(polled.Provider, polled.TrackUri ?? string.Empty);

    private static bool IsPolledSpotifyTrack(NowPlaying nowPlaying) =>
        nowPlaying.Provider == "spotify" && !string.IsNullOrEmpty(nowPlaying.TrackUri);

    private static TrackInfo ToTrackInfo(NowPlaying nowPlaying) =>
        new()
        {
            TrackName = nowPlaying.TrackName ?? string.Empty,
            Artist = nowPlaying.Artist ?? string.Empty,
            Album = nowPlaying.Album ?? string.Empty,
            TrackUri = nowPlaying.TrackUri ?? string.Empty,
            AlbumArtUrl = nowPlaying.ImageUrl,
            DurationMs = nowPlaying.DurationMs,
            Provider = nowPlaying.Provider,
            IsPlaying = nowPlaying.IsPlaying,
            ProgressMs = nowPlaying.ProgressMs,
            DeviceId = nowPlaying.DeviceId,
            DeviceName = nowPlaying.DeviceName,
        };

    private async Task ProcessChannelStateAsync(
        Guid channelId,
        NowPlaying? polled,
        NowPlaying? heard,
        DateTimeOffset observedAt,
        IPlaybackStateReader? playbackState,
        CancellationToken cancellationToken
    )
    {
        NowPlaying? nowPlaying = polled;
        if (nowPlaying is null)
        {
            int consecutiveNulls = _consecutiveNullPolls.AddOrUpdate(
                channelId,
                1,
                (_, count) => count + 1
            );

            // A lone blip: keep showing the last known (playing) state and don't publish anything for
            // it — there's nothing stale to correct here since nothing changed on the overlay's side yet.
            // A channel with no prior observation at all has no "last known playing state" to protect, so
            // its first-ever null still publishes immediately, same as before.
            if (consecutiveNulls < NullConfirmationTicks && _lastState.ContainsKey(channelId))
                return;
        }
        else
        {
            _consecutiveNullPolls.TryRemove(channelId, out _);
        }

        bool fedToEngine = await FeedSpotifyEngineAsync(channelId, nowPlaying, cancellationToken);

        // A request plays on another engine (a video over a held Spotify): the polled track is the one that
        // waits, not the one that is heard. Its engine got it above; it is never published as now playing.
        // The heard song is published in its place, unless the read gave the waiting track again.
        if (WaitsBehindAnotherEngine(playbackState?.StateOf(channelId), nowPlaying))
        {
            if (heard is null || WaitsBehindAnotherEngine(playbackState?.StateOf(channelId), heard))
                return;
            nowPlaying = heard;
            fedToEngine = false;
        }

        ChannelPlaybackSnapshot next = (nowPlaying is null) switch
        {
            true => new(
                false,
                null,
                0,
                0,
                100,
                observedAt,
                true,
                true,
                true,
                true,
                true,
                true,
                true,
                null
            ),
            false => new ChannelPlaybackSnapshot(
                nowPlaying.IsPlaying,
                nowPlaying.TrackName,
                nowPlaying.ProgressMs,
                nowPlaying.DurationMs,
                nowPlaying.Volume,
                observedAt,
                nowPlaying.CanSetShuffle,
                nowPlaying.CanSetRepeat,
                nowPlaying.CanSkipNext,
                nowPlaying.CanSkipPrevious,
                nowPlaying.CanSeek,
                nowPlaying.CanPause,
                nowPlaying.CanResume,
                nowPlaying.TrackUri,
                nowPlaying.RequestedBy,
                nowPlaying.Provider,
                nowPlaying.RepeatMode
            ),
        };

        bool changed =
            !_lastState.TryGetValue(channelId, out ChannelPlaybackSnapshot? previous)
            // First observation for this channel: publish once to establish the dashboard's baseline.
            || HasChanged(previous, next);

        _lastState[channelId] = next;

        if (!changed)
            return;

        await _eventBus.PublishAsync(
            new PlaybackStateChangedEvent
            {
                BroadcasterId = channelId,
                IsPlaying = next.IsPlaying,
                TrackName = next.TrackName,
                Artist = nowPlaying?.Artist,
                Album = nowPlaying?.Album,
                AlbumArtUrl = nowPlaying?.ImageUrl,
                DurationMs = nowPlaying?.DurationMs ?? 0,
                ProgressMs = next.ProgressMs,
                Provider = nowPlaying?.Provider,
                TrackUri = nowPlaying?.TrackUri,
                ArtistId = nowPlaying?.ArtistId,
                RequestedBy = nowPlaying?.RequestedBy,
                ShuffleEnabled = nowPlaying?.ShuffleEnabled ?? false,
                RepeatMode = nowPlaying?.RepeatMode ?? MusicRepeatMode.Off,
                VolumePercent = next.VolumePercent,
                ObservedAt = observedAt,
                CanSetShuffle = next.CanSetShuffle,
                CanSetRepeat = next.CanSetRepeat,
                CanSkipNext = next.CanSkipNext,
                CanSkipPrevious = next.CanSkipPrevious,
                CanSeek = next.CanSeek,
                CanPause = next.CanPause,
                CanResume = next.CanResume,
                FedToEngine = fedToEngine && nowPlaying is not null,
            },
            cancellationToken
        );

        if (
            previous is not null
            && nowPlaying is not null
            && next.TrackName is not null
            && next.TrackUri is not null
            && previous.TrackUri != next.TrackUri
        )
        {
            await _eventBus.PublishAsync(
                new TrackChangedEvent
                {
                    BroadcasterId = channelId,
                    TrackName = next.TrackName,
                    Artist = nowPlaying.Artist ?? "",
                    TrackUri = next.TrackUri,
                    AlbumArtUrl = nowPlaying.ImageUrl,
                    DurationMs = nowPlaying.DurationMs,
                    Provider = nowPlaying.Provider,
                },
                cancellationToken
            );
        }
    }

    private static bool HasChanged(ChannelPlaybackSnapshot previous, ChannelPlaybackSnapshot next)
    {
        if (previous.TrackName != next.TrackName || previous.TrackUri != next.TrackUri)
            return true;

        if (previous.IsPlaying != next.IsPlaying)
            return true;

        // The requester is matched once the provider reports the track's uri, which can be a poll after the
        // track started: without this the overlay keeps "nobody" for the whole song.
        if (previous.RequestedBy != next.RequestedBy)
            return true;

        // A volume change (streamer's phone, hardware knob, another app) is otherwise invisible to every
        // push-driven consumer — nothing about track/play-state/seek reflects it — so it needs its own
        // explicit check rather than falling out of the checks above.
        if (previous.VolumePercent != next.VolumePercent)
            return true;

        // A control permission can flip mid-track with nothing else changing (an ad break blocks skip/seek,
        // a restricted market blocks shuffle, …) — otherwise invisible to every check above.
        if (
            previous.CanSetShuffle != next.CanSetShuffle
            || previous.CanSetRepeat != next.CanSetRepeat
            || previous.CanSkipNext != next.CanSkipNext
            || previous.CanSkipPrevious != next.CanSkipPrevious
            || previous.CanSeek != next.CanSeek
            || previous.CanPause != next.CanPause
            || previous.CanResume != next.CanResume
        )
            return true;

        // A seek only makes sense to check while the same track keeps playing across both observations —
        // otherwise the track-change/play-flip branches above already cover it.
        if (!next.IsPlaying || !previous.IsPlaying)
            return false;

        double elapsedMs = (next.ObservedAt - previous.ObservedAt).TotalMilliseconds;
        double expectedProgressMs = previous.ProgressMs + elapsedMs;
        double drift = Math.Abs(next.ProgressMs - expectedProgressMs);
        return drift > SeekDriftToleranceMs;
    }

    private void RecordFailure(Guid channelId, DateTimeOffset now, Exception ex)
    {
        int failures =
            (
                _backoff.TryGetValue(channelId, out ChannelBackoff? existing) switch
                {
                    true => existing.ConsecutiveFailures,
                    false => 0,
                }
            ) + 1;

        // A reply the bot cannot read is not an overloaded provider: growing the wait only keeps the data stale
        // after the provider sends good data again (live 2026-12-03). It keeps the base retry.
        TimeSpan delay = (ex is JsonException) switch
        {
            true => BackoffBase,
            false => TimeSpan.FromMilliseconds(
                Math.Min(
                    BackoffCap.TotalMilliseconds,
                    BackoffBase.TotalMilliseconds * Math.Pow(2, failures - 1)
                )
            ),
        };

        _backoff[channelId] = new(failures, now + delay);

        _logger.LogWarning(
            ex,
            "MusicStatePollingService: poll failed for channel {ChannelId} (attempt {Attempt}) — backing off {DelaySeconds}s",
            channelId,
            failures,
            delay.TotalSeconds
        );
    }

    /// <summary>The last observed playback state for one channel, kept in memory only.</summary>
    private sealed record ChannelPlaybackSnapshot(
        bool IsPlaying,
        string? TrackName,
        int ProgressMs,
        int DurationMs,
        int VolumePercent,
        DateTimeOffset ObservedAt,
        bool CanSetShuffle,
        bool CanSetRepeat,
        bool CanSkipNext,
        bool CanSkipPrevious,
        bool CanSeek,
        bool CanPause,
        bool CanResume,
        string? TrackUri,
        string? RequestedBy = null,
        string? Provider = null,
        MusicRepeatMode RepeatMode = MusicRepeatMode.Off
    );

    /// <summary>Per-channel failure backoff state, kept in memory only.</summary>
    private sealed record ChannelBackoff(
        int ConsecutiveFailures,
        DateTimeOffset NextEligiblePollAt
    );
}
