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

namespace NomNomzBot.Infrastructure.Music;

/// <summary>A song request a moderator took out of the queue, kept so an undo can put it back.</summary>
/// <param name="Entry">The request itself.</param>
/// <param name="OwnerKey">The fair-queue owner key it was queued under.</param>
/// <param name="Position">The zero-based place it had.</param>
/// <param name="WasInFlight">True when it was the request already handed to the player.</param>
/// <param name="BlockedTrackId">The ban made together with the removal; null for a plain removal.</param>
internal sealed record RemovedSongRequest(
    SongRequestEntry Entry,
    string OwnerKey,
    int Position,
    bool WasInFlight,
    Guid? BlockedTrackId
);

/// <summary>
/// Remembers, per channel and song code, a removed or banned request for <see cref="Lifetime"/>. Songs that
/// one action removed stay together, so an undo can bring them all back. Taking an entry removes it, so one
/// undo restores one request.
/// </summary>
public sealed class RemovedSongRequestStore
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<(string BroadcasterId, string Code), HeldRequest> _held =
        new();
    private readonly TimeProvider _clock;
    private long _lastRemoval;

    public RemovedSongRequestStore(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
    }

    internal void Remember(string broadcasterId, RemovedSongRequest request) =>
        RememberTogether(broadcasterId, [request]);

    /// <summary>
    /// Keeps the songs one action removed. A removal gives a paid request its points back, so the kept copy
    /// is free: removing it a second time must not pay again. A request without a code cannot be named, so
    /// it is not kept.
    /// </summary>
    internal void RememberTogether(
        string broadcasterId,
        IReadOnlyCollection<RemovedSongRequest> requests
    )
    {
        DateTimeOffset now = _clock.GetUtcNow();
        foreach (KeyValuePair<(string BroadcasterId, string Code), HeldRequest> held in _held)
        {
            if (held.Value.ExpiresAt <= now)
                _held.TryRemove(held);
        }

        long removal = Interlocked.Increment(ref _lastRemoval);
        foreach (RemovedSongRequest request in requests)
        {
            if (request.Entry.Code.Length == 0)
                continue;

            RemovedSongRequest free = request with { Entry = request.Entry with { Cost = 0 } };
            _held[Key(broadcasterId, request.Entry.Code)] = new(free, now + Lifetime, removal);
        }
    }

    /// <summary>Removes and returns the held request; null when none is held or it expired.</summary>
    internal RemovedSongRequest? Take(string broadcasterId, string code)
    {
        if (!_held.TryRemove(Key(broadcasterId, code), out HeldRequest? held))
            return null;

        return held.ExpiresAt > _clock.GetUtcNow() ? held.Request : null;
    }

    /// <summary>
    /// Removes and returns every song of the channel's newest removal, in queue order. Empty when nothing is
    /// held any more.
    /// </summary>
    internal IReadOnlyList<RemovedSongRequest> TakeNewest(string broadcasterId)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        List<KeyValuePair<(string BroadcasterId, string Code), HeldRequest>> held =
        [
            .. _held.Where(pair =>
                pair.Key.BroadcasterId == broadcasterId && pair.Value.ExpiresAt > now
            ),
        ];
        if (held.Count == 0)
            return [];

        long newest = held.Max(pair => pair.Value.Removal);
        return
        [
            .. held.Where(pair => pair.Value.Removal == newest && _held.TryRemove(pair))
                .Select(pair => pair.Value.Request)
                .OrderBy(request => request.Position),
        ];
    }

    /// <summary>Drops the held requests of this person, so no undo can bring them back.</summary>
    internal void Forget(Guid personId) =>
        ForgetWhere((_, entry) => entry.RequesterUserId == personId);

    /// <summary>
    /// Drops the held requests made under one of these names in this channel. For a banned viewer, whose
    /// songs no undo may bring back.
    /// </summary>
    internal void ForgetRequester(string broadcasterId, IEnumerable<string> names)
    {
        HashSet<string> requesters = new(names, StringComparer.OrdinalIgnoreCase);
        ForgetWhere(
            (channel, entry) => channel == broadcasterId && requesters.Contains(entry.RequestedBy)
        );
    }

    private void ForgetWhere(Func<string, SongRequestEntry, bool> isMatch)
    {
        foreach (KeyValuePair<(string BroadcasterId, string Code), HeldRequest> held in _held)
        {
            if (isMatch(held.Key.BroadcasterId, held.Value.Request.Entry))
                _held.TryRemove(held);
        }
    }

    private static (string, string) Key(string broadcasterId, string code) =>
        (broadcasterId, code.Trim().ToUpperInvariant());

    /// <summary>One kept request, with the number of the removal it belongs to.</summary>
    private sealed record HeldRequest(
        RemovedSongRequest Request,
        DateTimeOffset ExpiresAt,
        long Removal
    );
}
