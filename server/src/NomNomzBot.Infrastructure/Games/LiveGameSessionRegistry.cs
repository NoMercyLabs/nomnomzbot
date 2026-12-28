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
using System.Diagnostics.CodeAnalysis;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Games;

namespace NomNomzBot.Infrastructure.Games;

/// <summary>
/// The in-memory half of one active round: the game, its manifest-derived timing, the participants and
/// their stakes, and the state bag the engine snapshots to <c>GameSession.StateJson</c> on every transition.
/// All mutation happens under <see cref="Gate"/> — chat input, ticks, and cancel serialize per session.
/// </summary>
public sealed class LiveGameSessionRuntime
{
    public required Guid SessionId { get; init; }
    public required Guid BroadcasterId { get; init; }
    public required ILiveGame Game { get; init; }
    public required Guid GameConfigId { get; init; }
    public required GameConfigView Config { get; init; }
    public required DateTime JoinClosesAt { get; init; }
    public Guid? OverlayWidgetId { get; init; }

    public SemaphoreSlim Gate { get; } = new(1, 1);
    public List<LiveGameParticipant> Participants { get; } = [];

    /// <summary>The chats that hear how the round ends: where it was started and where someone joined.</summary>
    public HashSet<Guid> Chats { get; } = [];
    public Dictionary<Guid, LiveGameStakeResult> Stakes { get; } = [];
    public Dictionary<string, object?> Data { get; } = [];
    public LiveGamePhase Phase { get; set; } = LiveGamePhase.Lobby;
    public DateTime? NextTickAt { get; set; }

    /// <summary>Resets on every successful clock advance; the runner force-cancels once this hits its threshold.</summary>
    public int TickFailureCount { get; set; }

    /// <summary>Set once the session settles or cancels — late chat/ticks bounce off instead of reviving it.</summary>
    public bool Terminal { get; set; }
}

/// <summary>
/// The singleton holder of every active round on this node, keyed by channel (at most one non-terminal
/// session per channel — D7). The chat listener's hot path is a lock-free lookup here, so chat stays cheap
/// while no game runs.
/// </summary>
public sealed class LiveGameSessionRegistry
{
    private readonly ConcurrentDictionary<Guid, LiveGameSessionRuntime> _active = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _startGates = new();
    private readonly ConcurrentDictionary<Guid, DateTime> _announcedWaits = new();

    /// <summary>
    /// True the first time it is called for one wait (identified by when the last round ended); false for every
    /// later call in that same wait, so an early join word is answered once per wait in each chat.
    /// </summary>
    public bool TryMarkWaitAnnounced(Guid chatChannelId, DateTime waitStartedAt)
    {
        lock (_announcedWaits)
        {
            if (
                _announcedWaits.TryGetValue(chatChannelId, out DateTime marked)
                && marked == waitStartedAt
            )
                return false;
            _announcedWaits[chatChannelId] = waitStartedAt;
            return true;
        }
    }

    /// <summary>
    /// The channel's start lock: two join keywords that arrive at once must open one round, not two.
    /// </summary>
    public SemaphoreSlim StartGate(Guid broadcasterId) =>
        _startGates.GetOrAdd(broadcasterId, _ => new SemaphoreSlim(1, 1));

    public bool TryGet(
        Guid broadcasterId,
        [NotNullWhen(true)] out LiveGameSessionRuntime? runtime
    ) => _active.TryGetValue(broadcasterId, out runtime);

    public bool TryRegister(LiveGameSessionRuntime runtime) =>
        _active.TryAdd(runtime.BroadcasterId, runtime);

    public void Remove(Guid broadcasterId, Guid sessionId)
    {
        if (
            _active.TryGetValue(broadcasterId, out LiveGameSessionRuntime? current)
            && current.SessionId == sessionId
        )
            _active.TryRemove(broadcasterId, out _);
    }

    public IReadOnlyList<LiveGameSessionRuntime> Snapshot() => [.. _active.Values];
}
