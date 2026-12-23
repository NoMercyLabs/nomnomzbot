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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Chat.Decoration;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.ValueObjects;
using NomNomzBot.Infrastructure.Chat.Jobs;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Resolves a message's badges to image urls from the cached Helix badge sets (chat-decoration spec §3.3). It builds a
/// (set id, version id) → urls lookup from the global set then the channel set — so a channel's own version overrides the
/// global on a collision — and maps each badge through it. A missing channel set is warmed once on demand (read-through),
/// so an offline channel, which the refresh worker no longer covers, still resolves its own badges. A failed warm is not
/// retried for <see cref="RetryAfter"/> and concurrent callers share one in-flight warm. An un-warmed badge resolves to
/// empty urls (the client falls back), never dropped.
/// </summary>
public sealed class ChatBadgeResolver : IChatBadgeResolver
{
    private static readonly IReadOnlyDictionary<string, string> NoUrls =
        new Dictionary<string, string>();

    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private readonly ChatSharedSetCache _sets;
    private readonly IServiceScopeFactory _scopes;

    // Keyed by the channel set's cache key, so a tenant channel and an off-bot channel share one guard.
    private readonly ConcurrentDictionary<string, DateTimeOffset> _failedUntil = new();
    private readonly ConcurrentDictionary<string, Task> _inFlight = new();

    public ChatBadgeResolver(ChatSharedSetCache sets, IServiceScopeFactory scopes)
    {
        _sets = sets;
        _scopes = scopes;
    }

    public async Task<IReadOnlyList<ResolvedChatBadge>> ResolveAsync(
        Guid broadcasterId,
        IReadOnlyList<ChatBadge> badges,
        CancellationToken ct = default
    ) =>
        await ResolveWithChannelSetAsync(
            ChatBadgeCacheKeys.Channel(broadcasterId),
            warmer => warmer.WarmChannelAsync(broadcasterId),
            badges,
            ct
        );

    public async Task<IReadOnlyList<ResolvedChatBadge>> ResolveByTwitchIdAsync(
        string twitchBroadcasterId,
        IReadOnlyList<ChatBadge> badges,
        CancellationToken ct = default
    ) =>
        await ResolveWithChannelSetAsync(
            ChatBadgeCacheKeys.TwitchChannel(twitchBroadcasterId),
            warmer => warmer.WarmTwitchChannelAsync(twitchBroadcasterId),
            badges,
            ct
        );

    private async Task<IReadOnlyList<ResolvedChatBadge>> ResolveWithChannelSetAsync(
        string channelKey,
        Func<ChatBadgeCacheWarmer, Task<bool>> warm,
        IReadOnlyList<ChatBadge> badges,
        CancellationToken ct
    )
    {
        if (badges.Count == 0)
            return [];

        Dictionary<(string Set, string Version), IReadOnlyDictionary<string, string>> index = new();
        if (!badges.All(PlatformChatBadges.IsPlatformBadge))
        {
            await IndexSetsAsync(index, ChatBadgeCacheKeys.Global, ct);
            await EnsureChannelSetAsync(channelKey, warm, ct);
            await IndexSetsAsync(index, channelKey, ct);
        }

        List<ResolvedChatBadge> resolved = new(badges.Count);
        foreach (ChatBadge badge in badges)
            resolved.Add(new(badge.SetId, badge.Id, badge.Info, UrlsFor(badge, index)));

        return resolved;
    }

    private static IReadOnlyDictionary<string, string> UrlsFor(
        ChatBadge badge,
        Dictionary<(string Set, string Version), IReadOnlyDictionary<string, string>> index
    )
    {
        if (PlatformChatBadges.IsPlatformBadge(badge))
            return PlatformChatBadges.UrlsFor(badge);
        return index.TryGetValue(
            (badge.SetId, badge.Id),
            out IReadOnlyDictionary<string, string>? found
        ) switch
        {
            true => found,
            false => NoUrls,
        };
    }

    private async Task EnsureChannelSetAsync(
        string channelKey,
        Func<ChatBadgeCacheWarmer, Task<bool>> warm,
        CancellationToken ct
    )
    {
        if (await _sets.GetAsync<IReadOnlyList<TwitchChatBadgeSet>>(channelKey, ct) is not null)
            return;
        if (
            _failedUntil.TryGetValue(channelKey, out DateTimeOffset until)
            && until > DateTimeOffset.UtcNow
        )
            return;

        Task warming = _inFlight.GetOrAdd(channelKey, key => WarmChannelAsync(key, warm));
        await warming.WaitAsync(ct);
        _inFlight.TryRemove(new KeyValuePair<string, Task>(channelKey, warming));
        // The warmer wrote the set behind the held copy.
        _sets.Forget(channelKey);
    }

    private async Task WarmChannelAsync(
        string channelKey,
        Func<ChatBadgeCacheWarmer, Task<bool>> warm
    )
    {
        bool warmed;
        try
        {
            await using AsyncServiceScope scope = _scopes.CreateAsyncScope();
            ChatBadgeCacheWarmer warmer =
                scope.ServiceProvider.GetRequiredService<ChatBadgeCacheWarmer>();
            warmed = await warm(warmer);
        }
        catch (Exception)
        {
            warmed = false;
        }

        if (warmed)
            _failedUntil.TryRemove(channelKey, out _);
        else
            _failedUntil[channelKey] = DateTimeOffset.UtcNow + RetryAfter;
    }

    private async Task IndexSetsAsync(
        Dictionary<(string Set, string Version), IReadOnlyDictionary<string, string>> index,
        string cacheKey,
        CancellationToken ct
    )
    {
        IReadOnlyList<TwitchChatBadgeSet>? sets = await _sets.GetAsync<
            IReadOnlyList<TwitchChatBadgeSet>
        >(cacheKey, ct);
        if (sets is null)
            return;

        foreach (TwitchChatBadgeSet set in sets)
        foreach (TwitchChatBadgeVersion version in set.Versions)
        {
            // Only keep sizes that actually resolved to a url. A cached version can carry null/empty image
            // urls (a partially-populated Helix payload deserialized into the non-null string fields); emitting
            // {"1":null,...} would serialize null values into a Dictionary<string,string> and break the client's
            // JSON parse of the WHOLE feed. Missing sizes are simply absent — the client falls back per key.
            Dictionary<string, string> urls = new(3);
            if (!string.IsNullOrEmpty(version.ImageUrl1x))
                urls["1"] = version.ImageUrl1x;
            if (!string.IsNullOrEmpty(version.ImageUrl2x))
                urls["2"] = version.ImageUrl2x;
            if (!string.IsNullOrEmpty(version.ImageUrl4x))
                urls["4"] = version.ImageUrl4x;
            index[(set.SetId, version.Id)] = urls;
        }
    }
}
