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

using NomNomzBot.Application.Chat.Services;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Process-wide <see cref="IRetractedChatRegistry"/>: per broadcaster, removed message ids and chatter ids with
/// the moment of removal, plus the moment of the last chat clear. An entry lives <see cref="Window"/>; each list
/// keeps at most <see cref="MaxEntriesPerKind"/> entries (the oldest go first).
/// </summary>
public sealed class RetractedChatRegistry(TimeProvider time) : IRetractedChatRegistry
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);
    public const int MaxEntriesPerKind = 1000;

    private readonly object _gate = new();
    private readonly Dictionary<Guid, ChannelRetractions> _channels = [];

    public void RetractMessage(Guid broadcasterId, string messageId)
    {
        if (string.IsNullOrEmpty(messageId))
            return;

        Write(broadcasterId, channel => Add(channel.Messages, messageId, time.GetUtcNow()));
    }

    public void RetractUser(Guid broadcasterId, string platform, string userId)
    {
        if (string.IsNullOrEmpty(userId))
            return;

        Write(
            broadcasterId,
            channel => Add(channel.Users, UserKey(platform, userId), time.GetUtcNow())
        );
    }

    public void RetractAll(Guid broadcasterId) =>
        Write(broadcasterId, channel => channel.ClearedAt = time.GetUtcNow());

    public bool IsRetracted(
        Guid broadcasterId,
        string messageId,
        string platform,
        string userId,
        DateTimeOffset messageAt
    )
    {
        DateTimeOffset now = time.GetUtcNow();
        DateTimeOffset at = messageAt == default ? now : messageAt;

        lock (_gate)
        {
            if (!_channels.TryGetValue(broadcasterId, out ChannelRetractions? channel))
                return false;

            return Live(channel.Messages, messageId, now) is not null
                || Live(channel.Users, UserKey(platform, userId), now) >= at
                || (channel.ClearedAt is { } cleared && now - cleared <= Window && cleared >= at);
        }
    }

    private static string UserKey(string platform, string userId) => $"{platform}:{userId}";

    private void Write(Guid broadcasterId, Action<ChannelRetractions> change)
    {
        lock (_gate)
        {
            if (!_channels.TryGetValue(broadcasterId, out ChannelRetractions? channel))
            {
                channel = new();
                _channels[broadcasterId] = channel;
            }

            change(channel);
            Prune(time.GetUtcNow());
        }
    }

    private static void Add(
        Dictionary<string, DateTimeOffset> entries,
        string key,
        DateTimeOffset at
    )
    {
        entries[key] = at;
        if (entries.Count > MaxEntriesPerKind)
            entries.Remove(entries.MinBy(pair => pair.Value).Key);
    }

    private static DateTimeOffset? Live(
        Dictionary<string, DateTimeOffset> entries,
        string key,
        DateTimeOffset now
    ) => entries.TryGetValue(key, out DateTimeOffset at) && now - at <= Window ? at : null;

    private void Prune(DateTimeOffset now)
    {
        foreach ((Guid id, ChannelRetractions channel) in _channels.ToList())
        {
            Expire(channel.Messages, now);
            Expire(channel.Users, now);
            if (channel.ClearedAt is { } cleared && now - cleared > Window)
                channel.ClearedAt = null;

            if (
                channel.Messages.Count == 0
                && channel.Users.Count == 0
                && channel.ClearedAt is null
            )
                _channels.Remove(id);
        }
    }

    private static void Expire(Dictionary<string, DateTimeOffset> entries, DateTimeOffset now)
    {
        List<string> expired = entries
            .Where(pair => now - pair.Value > Window)
            .Select(pair => pair.Key)
            .ToList();
        foreach (string key in expired)
            entries.Remove(key);
    }

    private sealed class ChannelRetractions
    {
        public Dictionary<string, DateTimeOffset> Messages { get; } = [];
        public Dictionary<string, DateTimeOffset> Users { get; } = [];
        public DateTimeOffset? ClearedAt { get; set; }
    }
}
