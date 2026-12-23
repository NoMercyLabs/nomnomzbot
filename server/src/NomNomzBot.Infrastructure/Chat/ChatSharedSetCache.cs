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

using Microsoft.Extensions.Caching.Memory;
using NomNomzBot.Application.Abstractions.Caching;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// A short in-process hold in front of <see cref="ICacheService"/> for the sets every chat line needs: emote sets,
/// badge sets, cheermotes and the channel's decoration rules. The distributed cache parses the whole stored value on
/// every read, so a page of 200 lines would fetch and parse the same sets hundreds of times. One read per key serves
/// every line inside <see cref="Window"/>; an absent value is held too. Every caller gets the same instance, so a
/// value read here must never be changed.
/// </summary>
public sealed class ChatSharedSetCache
{
    /// <summary>How long one read is reused. Short, so a new emote or badge still shows quickly.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private const string HeldPrefix = "chat:shared:";

    private readonly ICacheService _cache;
    private readonly IMemoryCache _memory;
    private readonly TimeProvider _clock;

    public ChatSharedSetCache(ICacheService cache, IMemoryCache memory, TimeProvider clock)
    {
        _cache = cache;
        _memory = memory;
        _clock = clock;
    }

    public async Task<T?> GetAsync<T>(string key, CancellationToken ct = default)
        where T : class
    {
        if (
            _memory.TryGetValue(HeldPrefix + key, out Held? held)
            && held is not null
            && _clock.GetUtcNow() - held.ReadAt < Window
        )
            return (T?)held.Value;

        T? value = await _cache.GetAsync<T>(key, ct);
        Hold(key, value);
        return value;
    }

    public async Task SetAsync<T>(
        string key,
        T value,
        TimeSpan expiry,
        CancellationToken ct = default
    )
        where T : class
    {
        await _cache.SetAsync(key, value, expiry, ct);
        Hold(key, value);
    }

    public async Task RemoveAsync(string key, CancellationToken ct = default)
    {
        await _cache.RemoveAsync(key, ct);
        Forget(key);
    }

    /// <summary>Drops the held copy, so the next read sees what another writer just stored.</summary>
    public void Forget(string key) => _memory.Remove(HeldPrefix + key);

    private void Hold(string key, object? value) =>
        _memory.Set(HeldPrefix + key, new Held(value, _clock.GetUtcNow()), Window);

    private sealed record Held(object? Value, DateTimeOffset ReadAt);
}
