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

using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Infrastructure.Moderation;

/// <inheritdoc cref="IModerationListService"/>
public sealed class ModerationListService(IModerationService moderation, ICacheService cache)
    : IModerationListService
{
    // One walk costs a Twitch call per 100 rows, so typing a search must not walk the list again per letter.
    private static readonly TimeSpan ReadLifetime = TimeSpan.FromSeconds(30);

    public async Task<Result<PagedList<BannedUserDto>>> GetBansAsync(
        string broadcasterId,
        ModerationListQuery query,
        CancellationToken ct = default
    )
    {
        Result<List<BannedUserDto>> bans = await ReadAsync(
            BansKey(broadcasterId),
            query,
            () => moderation.GetBannedUsersAsync(broadcasterId, ct),
            ct
        );
        if (bans.IsFailure)
            return bans.ToTyped<PagedList<BannedUserDto>>();

        return Result.Success(
            PageOf(bans.Value, query, ban => [ban.Username, ban.UserId, ban.Reason, ban.BannedBy])
        );
    }

    public async Task<Result<PagedList<string>>> GetBlockedTermsAsync(
        string broadcasterId,
        Guid operatorUserId,
        ModerationListQuery query,
        CancellationToken ct = default
    )
    {
        Result<List<string>> terms = await ReadAsync(
            BlockedTermsKey(broadcasterId, operatorUserId),
            query,
            () => moderation.GetBlockedTermsAsync(broadcasterId, operatorUserId, ct),
            ct
        );
        if (terms.IsFailure)
            return terms.ToTyped<PagedList<string>>();

        return Result.Success(PageOf(terms.Value, query, term => [term]));
    }

    public Task ForgetBansAsync(string broadcasterId, CancellationToken ct = default) =>
        cache.RemoveAsync(BansKey(broadcasterId), ct);

    public Task ForgetBlockedTermsAsync(
        string broadcasterId,
        Guid operatorUserId,
        CancellationToken ct = default
    ) => cache.RemoveAsync(BlockedTermsKey(broadcasterId, operatorUserId), ct);

    private static string BansKey(string broadcasterId) => $"moderation:bans:{broadcasterId}";

    // Per operator: Twitch answers each operator by their own permissions.
    private static string BlockedTermsKey(string broadcasterId, Guid operatorUserId) =>
        $"moderation:blocked-terms:{broadcasterId}:{operatorUserId}";

    private async Task<Result<List<T>>> ReadAsync<T>(
        string key,
        ModerationListQuery query,
        Func<Task<Result<List<T>>>> readLive,
        CancellationToken ct
    )
    {
        bool opensTheList =
            string.IsNullOrWhiteSpace(query.Search) && query.Pagination is null or { Page: 1 };
        if (!opensTheList && await cache.GetAsync<List<T>>(key, ct) is { } kept)
            return Result.Success(kept);

        Result<List<T>> live = await readLive();
        if (live.IsSuccess)
            await cache.SetAsync(key, live.Value, ReadLifetime, ct);

        return live;
    }

    private static PagedList<T> PageOf<T>(
        List<T> rows,
        ModerationListQuery query,
        Func<T, string?[]> searchedTexts
    )
    {
        string search = query.Search?.Trim() ?? string.Empty;
        List<T> matches =
        [
            .. rows.Where(row =>
                searchedTexts(row)
                    .Any(text => text?.Contains(search, StringComparison.OrdinalIgnoreCase) == true)
            ),
        ];
        if (query.Pagination is not { } pagination)
            return new(matches, 1, Math.Max(1, matches.Count), matches.Count);

        List<T> page =
        [
            .. matches
                .Skip((pagination.Page - 1) * pagination.PageSize)
                .Take(pagination.PageSize),
        ];

        return new(page, pagination.Page, pagination.PageSize, matches.Count);
    }
}
