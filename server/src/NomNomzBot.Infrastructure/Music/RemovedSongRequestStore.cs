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
/// Remembers, per channel and song code, a removed or banned request for <see cref="Lifetime"/>. Taking an
/// entry removes it, so one undo restores one request.
/// </summary>
public sealed class RemovedSongRequestStore
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<
        (string BroadcasterId, string Code),
        (RemovedSongRequest Request, DateTimeOffset ExpiresAt)
    > _held = new();
    private readonly TimeProvider _clock;

    public RemovedSongRequestStore(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
    }

    internal void Remember(string broadcasterId, RemovedSongRequest request)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        foreach ((string BroadcasterId, string Code) key in _held.Keys)
        {
            if (
                _held.TryGetValue(
                    key,
                    out (RemovedSongRequest Request, DateTimeOffset ExpiresAt) old
                )
                && old.ExpiresAt <= now
            )
                _held.TryRemove(key, out _);
        }

        _held[Key(broadcasterId, request.Entry.Code)] = (request, now + Lifetime);
    }

    /// <summary>Removes and returns the held request; null when none is held or it expired.</summary>
    internal RemovedSongRequest? Take(string broadcasterId, string code)
    {
        if (
            !_held.TryRemove(
                Key(broadcasterId, code),
                out (RemovedSongRequest Request, DateTimeOffset ExpiresAt) held
            )
        )
            return null;

        return held.ExpiresAt > _clock.GetUtcNow() ? held.Request : null;
    }

    /// <summary>Drops the held requests of this person, so no undo can bring them back.</summary>
    internal void Forget(Guid personId)
    {
        foreach (
            KeyValuePair<
                (string BroadcasterId, string Code),
                (RemovedSongRequest Request, DateTimeOffset ExpiresAt)
            > held in _held
        )
        {
            if (held.Value.Request.Entry.RequesterUserId == personId)
                _held.TryRemove(held);
        }
    }

    private static (string, string) Key(string broadcasterId, string code) =>
        (broadcasterId, code.Trim().ToUpperInvariant());
}
