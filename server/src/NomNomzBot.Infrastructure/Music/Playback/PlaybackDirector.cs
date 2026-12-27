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

using NomNomzBot.Application.Contracts.Security;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Infrastructure.Music.Playback;

/// <summary>
/// The one owner of playback state for a channel (music-playback-determinism.md section 2).
/// Engines report, the queue says what is next, and this class decides. One input runs at a time;
/// every state change is journaled as one <see cref="PlaybackTransitionedEvent"/>.
/// </summary>
public sealed partial class PlaybackDirector : IDisposable
{
    /// <summary>Remaining time of the owner's track at which a waiting request takes over.</summary>
    private const int NearEndMs = 6_000;

    private static readonly TimeSpan StartDeadline = TimeSpan.FromSeconds(10);

    /// <summary>Progress at or under which Previous goes to the last played item instead of the start.</summary>
    private const int RestartThresholdMs = 3_000;

    /// <summary>A report this soon after a command of ours is the echo of that command, not the owner.</summary>
    private static readonly TimeSpan OwnerEcho = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan StopWait = TimeSpan.FromSeconds(2);

    private readonly Guid _broadcasterId;
    private readonly Dictionary<EngineKind, IPlaybackEngine> _engines;
    private readonly IPlaybackQueue _queue;
    private readonly TimeProvider _time;
    private readonly IEventBus _bus;
    private readonly PlayedHistory _history = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Func<EngineSignal, Task> _onSignal;
    private readonly IOutboundSanctionAccessor? _sanctions;
    private readonly IHeldSpotifyStore? _heldSpotify;
    private readonly IYouTubeOffSwitch? _youTubeOff;

    private readonly Dictionary<EngineKind, EngineReport> _reports = [];
    private readonly Dictionary<EngineKind, DateTimeOffset> _lastSent = [];

    /// <summary>Foreign engines already journaled as silenced; cleared when the engine reports not playing.</summary>
    private readonly HashSet<EngineKind> _silencedForeign = [];

    /// <summary>Engines already read once by <see cref="FindOwnerMusicAsync"/>; each is probed at most once.</summary>
    private readonly HashSet<EngineKind> _probed = [];
    private int _volume = 100;

    /// <summary>False until the owner sets a level or Spotify reports one; a restart starts here.</summary>
    private bool _volumeKnown;
    private bool _volumeLoaded;
    private readonly IOwnerVolumeStore? _volumeStore;
    private bool _muted;

    /// <summary>Set by <see cref="IgnoreAsync"/> while one input runs; <see cref="HandleAsync"/> reads it as the outcome.</summary>
    private bool _ignored;

    /// <summary>The share of the owner level while bot audio plays; null when no duck is active.</summary>
    private int? _duckPercent;

    private QueueMark? _lastJournaledTick;
    private EngineReport? _ownerReport;
    private string? _confirmedDeviceId;
    private OwnerMusicMemory? _memory;
    private EngineKind? _stopWait;
    private DateTimeOffset _stopDeadline;
    private DateTimeOffset? _startDeadline;

    public PlaybackDirector(
        Guid broadcasterId,
        IEnumerable<IPlaybackEngine> engines,
        IPlaybackQueue queue,
        TimeProvider time,
        IEventBus bus,
        IOutboundSanctionAccessor? sanctions = null,
        IHeldSpotifyStore? heldSpotify = null,
        IYouTubeOffSwitch? youTubeOff = null,
        IOwnerVolumeStore? volumeStore = null
    )
    {
        _volumeStore = volumeStore;
        _broadcasterId = broadcasterId;
        _sanctions = sanctions;
        _heldSpotify = heldSpotify;
        _youTubeOff = youTubeOff;
        _engines = engines.ToDictionary(e => e.Kind);
        _queue = queue;
        _time = time;
        _bus = bus;
        _onSignal = signal => HandleAsync(signal);
        foreach (IPlaybackEngine engine in _engines.Values)
            engine.Reports += _onSignal;
    }

    public PlaybackState State { get; private set; } = PlaybackState.Idle;

    /// <summary>The music volume and mute the director holds.</summary>
    public PlaybackLevel Level => new(_volume, _muted);

    /// <summary>The item that most recently started playing, or null when none has.</summary>
    public PlaybackItem? LastPlayed => _history.Last;

    /// <summary>Applies one input in order and says whether the state handled it or ignored it.</summary>
    public async Task<PlaybackInputOutcome> HandleAsync(
        PlaybackInput input,
        CancellationToken ct = default
    )
    {
        using IDisposable? sanction = ClaimQueueSanction();
        await _gate.WaitAsync(ct);
        try
        {
            if (input is RequesterErased erased)
            {
                ForgetRequester(erased.PersonId);
                return PlaybackInputOutcome.Applied;
            }

            input = AsRequestedCopy(input);
            await RestoreVolumeAsync(input, ct);
            await ObserveHeldRecoveryAsync(input, ct);
            await ObserveSpotifyReturnAsync(input, ct);
            RenewReportDeadline(input);
            await FollowSpotifyOverLostVideoAsync(input, ct);
            await RaiseDueDeadlinesAsync(ct);
            _ignored = WaitsForHeldRecovery(input);
            if (!_ignored)
                await ApplyAsync(input, ct);
            bool ignored = _ignored;
            await DrivePlannedHandOverAsync(ct);
            _ignored = ignored;
            PlaybackInputOutcome outcome = _ignored switch
            {
                true => PlaybackInputOutcome.Ignored,
                false => PlaybackInputOutcome.Applied,
            };
            await LineUpNextSpotifyAsync(input.GetType().Name, ct);
            _queue.LockThrough(PendingNextId());
            await ForgetFinishedHoldAsync(ct);

            return outcome;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Raises the stop-wait and start deadlines that have passed.</summary>
    public async Task CheckDeadlinesAsync(CancellationToken ct = default)
    {
        using IDisposable? sanction = ClaimQueueSanction();
        await _gate.WaitAsync(ct);
        try
        {
            await RaiseDueDeadlinesAsync(ct);
            await DrivePlannedHandOverAsync(ct);
            await LineUpNextSpotifyAsync(nameof(CheckDeadlinesAsync), ct);
            await ApplyYouTubeOffSwitchAsync(ct);
            await ForgetFinishedHoldAsync(ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Every input first raises the deadlines that passed, so a late input sees them in order; the channel's
    /// <see cref="PlaybackDeadlineTimer"/> raises them when no input arrives.
    /// </summary>
    private async Task RaiseDueDeadlinesAsync(CancellationToken ct)
    {
        if (HeldRecoveryDue())
        {
            await FinishHeldRecoveryAsync(ct);
            return;
        }

        if (SpotifyReturnDue())
        {
            await RetrySpotifyReturnAsync(ct);
            return;
        }

        if (ReportDeadlinePassed())
        {
            await LoseVideoAsync(ct);
            return;
        }

        if (State.Kind != PlaybackStateKind.Starting)
            return;

        DateTimeOffset now = _time.GetUtcNow();
        if (_stopWait is not null && now >= _stopDeadline)
        {
            _stopWait = null;
            await MoveAsync(State, "StopTimeout", "stop_unconfirmed");
            await SendStartAsync(State.Item!, "StopTimeout", ct);
        }
        else if (_startDeadline is { } deadline && now >= deadline)
        {
            await ApplyAsync(new StartTimeout(), ct);
        }
    }

    /// <summary>
    /// A poll, a player report or a deadline drives the queue with no user behind it; the channel's own
    /// song-request configuration is the basis for those engine commands. A user action already in force
    /// stays the recorded basis.
    /// </summary>
    private IDisposable? ClaimQueueSanction() =>
        (_sanctions is null || _sanctions.Current is not null) switch
        {
            true => null,
            false => _sanctions.Begin(
                OutboundSanction.ChannelConfiguration("music:song_request_queue")
            ),
        };

    public void Dispose()
    {
        foreach (IPlaybackEngine engine in _engines.Values)
            engine.Reports -= _onSignal;
        _gate.Dispose();
    }

    private Task ApplyAsync(PlaybackInput input, CancellationToken ct)
    {
        if (input is EngineReport report)
        {
            _reports[report.Engine] = report;
            _reportAt[report.Engine] = _time.GetUtcNow();
        }

        return Dispatch(input, ct);
    }

    private Task Dispatch(PlaybackInput input, CancellationToken ct) =>
        State.Kind switch
        {
            PlaybackStateKind.PausedByOwner => OnPausedAsync(input, ct),
            PlaybackStateKind.Idle => OnIdleAsync(input, ct),
            PlaybackStateKind.Starting => OnStartingAsync(input, ct),
            PlaybackStateKind.Playing => OnPlayingAsync(input, ct),
            PlaybackStateKind.Blocked => OnBlockedAsync(input, ct),
            _ => IgnoreAsync(input),
        };

    /// <summary>Sets the new state and journals it. Every state change goes through here.</summary>
    private async Task MoveAsync(
        PlaybackState to,
        string inputName,
        string reason,
        string? itemId = null
    )
    {
        PlaybackState from = State;
        State = to;
        TrackReportDeadline(from, to);
        if (to.Kind != PlaybackStateKind.Blocked)
            _outputWait = null;
        if (to.Kind != PlaybackStateKind.Starting)
        {
            _cutPending = null;
            _stopWait = null;
            _startDeadline = null;
        }

        await _bus.PublishAsync(
            new PlaybackTransitionedEvent
            {
                BroadcasterId = _broadcasterId,
                OccurredAt = _time.GetUtcNow(),
                From = from.Kind.ToString(),
                To = to.Kind.ToString(),
                Input = inputName,
                Engine = to.Engine?.ToString(),
                QueueItemId = itemId ?? to.Item?.Id,
                Reason = reason,
            }
        );
    }

    private Task MoveAsync(PlaybackState to, PlaybackInput input, string reason) =>
        IsRepeatedTick(to, input) switch
        {
            true => Task.CompletedTask,
            false => MoveAsync(to, input.GetType().Name, reason),
        };

    /// <summary>
    /// The poller sends RequestAdded on every tick. One that changes neither the state nor the queue since the
    /// last journaled one is not a transition, so it is not journaled (it was most of the journal).
    /// </summary>
    private bool IsRepeatedTick(PlaybackState to, PlaybackInput input)
    {
        if (input is not RequestAdded || to != State)
            return false;

        QueueMark mark = new(_queue.Head?.Id, _queue.Snapshot.Count);
        if (mark.HeadId is null || mark == _lastJournaledTick)
            return true;

        _lastJournaledTick = mark;

        return false;
    }

    /// <summary>An input the table does not list. A poll report is not journaled (it would flood).</summary>
    private Task IgnoreAsync(PlaybackInput input)
    {
        _ignored = true;

        return input is EngineReport ? Task.CompletedTask : MoveAsync(State, input, "ignored");
    }

    /// <summary>What was playing on an engine before a queue item took over (rules 12 and 13).</summary>
    private sealed record OwnerMusicMemory(EngineKind Engine, bool WasPlaying);

    /// <summary>The queue as a RequestAdded that held the state saw it: its head and its length.</summary>
    private sealed record QueueMark(string? HeadId, int Count);
}
