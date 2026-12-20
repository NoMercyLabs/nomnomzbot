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
using NomNomzBot.Domain.Chat.Events;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// Remembers the chat lines the bot dropped because a moderation row held them, so a later approval can
/// hand the very same line back. Every path that wants to run a dropped line claims it first, atomically:
/// the first claim wins and the line runs once. Entries expire: a line nobody approves in time is gone.
/// </summary>
public sealed class HeldChatLineLedger(TimeProvider timeProvider)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, Entry> _lines = new();

    private sealed record Entry(ChatMessageReceivedEvent Line, DateTimeOffset At, bool Claimed);

    /// <summary>Keeps the first drop of a message; a redelivery while it is still held changes nothing.</summary>
    public void RememberDropped(ChatMessageReceivedEvent line)
    {
        Trim();
        _lines.TryAdd(
            KeyOf(line.BroadcasterId, line.MessageId),
            new(line, timeProvider.GetUtcNow(), Claimed: false)
        );
    }

    /// <summary>The dropped line on its first claim; null when none was dropped or it was claimed already.</summary>
    public ChatMessageReceivedEvent? Claim(Guid broadcasterId, string messageId)
    {
        string key = KeyOf(broadcasterId, messageId);
        while (_lines.TryGetValue(key, out Entry? entry) && !entry.Claimed)
            if (_lines.TryUpdate(key, entry with { Claimed = true }, entry))
                return entry.Line;
        return null;
    }

    /// <summary>
    /// Whether a delivered, released line may run now: yes when the bot never dropped it, or when this call
    /// claims the dropped one. A line never dropped is claimed here too, so a drop or approval that
    /// comes late finds it claimed. No when an approval or another delivery claimed it first.
    /// </summary>
    public bool MayRun(ChatMessageReceivedEvent line) =>
        _lines.TryAdd(
            KeyOf(line.BroadcasterId, line.MessageId),
            new(line, timeProvider.GetUtcNow(), Claimed: true)
        ) || Claim(line.BroadcasterId, line.MessageId) is not null;

    private void Trim()
    {
        DateTimeOffset cutoff = timeProvider.GetUtcNow() - Lifetime;
        foreach (KeyValuePair<string, Entry> pair in _lines)
            if (pair.Value.At < cutoff)
                _lines.TryRemove(pair.Key, out _);
    }

    private static string KeyOf(Guid broadcasterId, string messageId) =>
        $"{broadcasterId:N}:{messageId}";
}
