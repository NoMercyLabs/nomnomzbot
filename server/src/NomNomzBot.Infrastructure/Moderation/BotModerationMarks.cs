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
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The in-memory <see cref="IBotModerationMarks"/>. A mark lives long enough for Twitch's EventSub notice to
/// arrive, then expires, so a stale mark never makes a later manual ban speak.
/// </summary>
public sealed class BotModerationMarks(TimeProvider clock) : IBotModerationMarks
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _marks = new();

    private readonly ConcurrentDictionary<string, DateTimeOffset> _issued = new();

    public void Mark(string targetUserId, string action)
    {
        DateTimeOffset now = clock.GetUtcNow();
        foreach (KeyValuePair<string, DateTimeOffset> mark in _marks)
            if (mark.Value <= now)
                _marks.TryRemove(mark.Key, out _);
        foreach (KeyValuePair<string, DateTimeOffset> issued in _issued)
            if (issued.Value <= now)
                _issued.TryRemove(issued.Key, out _);

        string key = KeyOf(targetUserId, action);
        _marks[key] = now + Lifetime;
        _issued[key] = now + Lifetime;
    }

    public bool WasIssuedByBot(string targetUserId, string action) =>
        _issued.TryGetValue(KeyOf(targetUserId, action), out DateTimeOffset expires)
        && expires > clock.GetUtcNow();

    public bool Consume(string targetUserId, string action) =>
        _marks.TryRemove(KeyOf(targetUserId, action), out DateTimeOffset expires)
        && expires > clock.GetUtcNow();

    private static string KeyOf(string targetUserId, string action) => $"{action}:{targetUserId}";
}
