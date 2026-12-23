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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// The operator's OWN emotes across every channel they can use them in, from Get User Emotes on their own token. The
/// walk is cursor-paged and slow, so the last known set answers at once and is refreshed behind the request when it is
/// older than <see cref="FreshFor"/>. Only an operator with no known set waits for Twitch. The set is stored under the
/// operator's Twitch id, so one operator never sees another's emotes.
/// </summary>
public sealed class ChatPersonalEmotes
{
    // The set changes with every subscription, and Twitch sends no event for it.
    private static readonly TimeSpan FreshFor = TimeSpan.FromSeconds(30);

    // An operator who lost the permission or unlinked Twitch can no longer refresh; the set must not outlive that.
    private static readonly TimeSpan KeptFor = TimeSpan.FromDays(1);

    // A backstop, not an expected ceiling: a heavy multi-channel subscriber reaches several thousand emotes, and
    // 50 pages of 100 covers any real account. Hitting it is logged at warning.
    private const int MaxPages = 50;

    private readonly ICacheService _cache;
    private readonly ITwitchChatAssetsApi _assets;
    private readonly ChatPersonalEmoteRefresher _refresher;
    private readonly TimeProvider _clock;
    private readonly ILogger<ChatPersonalEmotes> _logger;

    public ChatPersonalEmotes(
        ICacheService cache,
        ITwitchChatAssetsApi assets,
        ChatPersonalEmoteRefresher refresher,
        TimeProvider clock,
        ILogger<ChatPersonalEmotes> logger
    )
    {
        _cache = cache;
        _assets = assets;
        _refresher = refresher;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>The operator's set for the viewed channel. Empty when there is none and Twitch cannot give one.</summary>
    public async Task<IReadOnlyList<ChatEmote>> GetAsync(
        Guid operatorUserId,
        string operatorTwitchId,
        string? broadcasterTwitchId,
        CancellationToken ct = default
    )
    {
        string key = ChatEmoteCacheKeys.TwitchUser(operatorTwitchId, broadcasterTwitchId);
        IReadOnlyList<ChatEmote>? known = await _cache.GetAsync<IReadOnlyList<ChatEmote>>(key, ct);
        if (known is null)
            return await FetchAsync(key, operatorUserId, broadcasterTwitchId, ct) ?? [];

        DateTimeOffset? fetchedAt = await _cache.GetAsync<DateTimeOffset?>(
            ChatEmoteCacheKeys.FetchedAt(key),
            ct
        );
        TimeSpan? age = _clock.GetUtcNow() - fetchedAt;
        if (age >= KeptFor)
            return await FetchAsync(key, operatorUserId, broadcasterTwitchId, ct) ?? [];

        // A set with no stamp has an unknown age, so it is refreshed too.
        if (age is null || age > FreshFor)
            _refresher.Start(
                key,
                (emotes, refreshCt) =>
                    emotes.FetchAsync(key, operatorUserId, broadcasterTwitchId, refreshCt)
            );

        return known;
    }

    // Stores and returns the whole set, or null (storing nothing) when any page fails.
    private async Task<IReadOnlyList<ChatEmote>?> FetchAsync(
        string key,
        Guid operatorUserId,
        string? broadcasterTwitchId,
        CancellationToken ct
    )
    {
        List<ChatEmote> mapped = [];
        string? cursor = null;
        int page = 0;

        do
        {
            Result<TwitchPage<TwitchUserEmote>> fetched =
                await _assets.GetUserEmotesAsOperatorAsync(
                    operatorUserId,
                    broadcasterTwitchId,
                    cursor,
                    ct
                );
            if (fetched.IsFailure)
            {
                _logger.LogDebug(
                    "Twitch user emotes fetch failed for operator {OperatorUserId}: {Error}",
                    operatorUserId,
                    fetched.ErrorMessage
                );
                return null;
            }

            mapped.AddRange(fetched.Value.Items.Select(TwitchEmoteMapper.FromUser));

            cursor = fetched.Value.NextCursor;
            page++;
        } while (cursor is not null && page < MaxPages);

        if (cursor is not null)
            _logger.LogWarning(
                "Twitch user emotes for operator {OperatorUserId} hit the {MaxPages}-page cap and were truncated",
                operatorUserId,
                MaxPages
            );

        await _cache.SetAsync<IReadOnlyList<ChatEmote>>(key, mapped, KeptFor, ct);
        await _cache.SetAsync<DateTimeOffset?>(
            ChatEmoteCacheKeys.FetchedAt(key),
            _clock.GetUtcNow(),
            KeptFor,
            ct
        );
        return mapped;
    }
}
