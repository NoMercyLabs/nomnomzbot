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
/// hand the very same line back once. It also remembers which ids were handed back, so a second delivery of
/// the same message does nothing. Entries expire: a line nobody approves in time is gone for good.
/// </summary>
public sealed class HeldChatLineLedger(TimeProvider timeProvider)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    private readonly ConcurrentDictionary<string, Entry> _dropped = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> _replayed = new();

    private sealed record Entry(ChatMessageReceivedEvent Line, DateTimeOffset At);

    public void RememberDropped(ChatMessageReceivedEvent line)
    {
        Trim();
        _dropped[KeyOf(line.BroadcasterId, line.MessageId)] = new(line, timeProvider.GetUtcNow());
    }

    /// <summary>The dropped line for this message, removed from the ledger; null when none was dropped.</summary>
    public ChatMessageReceivedEvent? TakeDropped(Guid broadcasterId, string messageId) =>
        _dropped.TryRemove(KeyOf(broadcasterId, messageId), out Entry? entry) ? entry.Line : null;

    public void MarkReplayed(Guid broadcasterId, string messageId) =>
        _replayed[KeyOf(broadcasterId, messageId)] = timeProvider.GetUtcNow();

    public bool WasReplayed(Guid broadcasterId, string messageId) =>
        _replayed.ContainsKey(KeyOf(broadcasterId, messageId));

    private void Trim()
    {
        DateTimeOffset cutoff = timeProvider.GetUtcNow() - Lifetime;
        foreach (KeyValuePair<string, Entry> pair in _dropped)
            if (pair.Value.At < cutoff)
                _dropped.TryRemove(pair.Key, out _);
        foreach (KeyValuePair<string, DateTimeOffset> pair in _replayed)
            if (pair.Value < cutoff)
                _replayed.TryRemove(pair.Key, out _);
    }

    private static string KeyOf(Guid broadcasterId, string messageId) =>
        $"{broadcasterId:N}:{messageId}";
}
