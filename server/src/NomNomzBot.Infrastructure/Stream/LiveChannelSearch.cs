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

using System.Text.RegularExpressions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Application.Raids;

namespace NomNomzBot.Infrastructure.Stream;

/// <summary>
/// Joins two Twitch reads: the name search, which gives the picture, and the live streams, which give the
/// viewers. The typed name is also read as a login, because the search can miss a small channel.
/// </summary>
internal sealed partial class LiveChannelSearch(ITwitchSearchApi search, ITwitchStreamsApi streams)
    : ILiveChannelSearch
{
    private const int SearchSize = 50;
    private const int Shown = 20;

    public async Task<Result<IReadOnlyList<LiveChannel>>> FindAsync(
        string query,
        CancellationToken cancellationToken = default
    )
    {
        string name = query.Trim().TrimStart('@').ToLowerInvariant();
        if (name.Length == 0)
            return Result.Success<IReadOnlyList<LiveChannel>>([]);

        Result<TwitchPage<TwitchSearchChannel>> hits = await search.SearchChannelsAsync(
            name,
            liveOnly: true,
            new(PageSize: SearchSize),
            cancellationToken
        );
        if (hits.IsFailure)
            return Result.Failure<IReadOnlyList<LiveChannel>>(hits.ErrorMessage, hits.ErrorCode);

        Dictionary<string, LiveChannel> found = hits
            .Value.Items.Select(ToLiveChannel)
            .DistinctBy(channel => channel.Id)
            .ToDictionary(channel => channel.Id);

        // A live-only search still gives channels that just ended: those have no start time.
        HashSet<string> ended =
        [
            .. hits.Value.Items.Where(hit => hit.StartedAt is null).Select(hit => hit.Id),
        ];

        foreach (TwitchStream stream in await StreamsAsync(name, found.Values, cancellationToken))
        {
            found[stream.UserId] = WithStream(found.GetValueOrDefault(stream.UserId), stream);
            ended.Remove(stream.UserId);
        }

        foreach (string id in ended)
            found.Remove(id);

        return Result.Success<IReadOnlyList<LiveChannel>>([
            .. found
                .Values.OrderBy(channel => Distance(channel, name))
                .ThenByDescending(channel => channel.ViewerCount ?? 0)
                .Take(Shown),
        ]);
    }

    // Without this read the list still works, only without viewers.
    private async Task<IReadOnlyList<TwitchStream>> StreamsAsync(
        string name,
        IEnumerable<LiveChannel> found,
        CancellationToken cancellationToken
    )
    {
        // Twitch refuses the whole read for one malformed login.
        IEnumerable<string> typed = LoginPattern().IsMatch(name) ? [name] : [];
        List<string> logins =
        [
            .. found
                .Select(channel => channel.Login)
                .Concat(typed)
                .Distinct(StringComparer.OrdinalIgnoreCase),
        ];
        if (logins.Count == 0)
            return [];

        Result<TwitchPage<TwitchStream>> live = await streams.GetStreamsAsync(
            new(UserLogins: logins),
            new(),
            cancellationToken
        );

        return live.IsSuccess ? live.Value.Items : [];
    }

    private static LiveChannel ToLiveChannel(TwitchSearchChannel hit) =>
        new(
            hit.Id,
            hit.DisplayName,
            hit.BroadcasterLogin,
            NullIfEmpty(hit.ThumbnailUrl),
            NullIfEmpty(hit.GameName),
            null
        );

    private static LiveChannel WithStream(LiveChannel? hit, TwitchStream stream) =>
        new(
            stream.UserId,
            stream.UserName,
            stream.UserLogin,
            hit?.ThumbnailUrl,
            NullIfEmpty(stream.GameName),
            stream.ViewerCount
        );

    // 0 the name itself, 1 starts with it, 2 holds it, 3 matched by Twitch on something else.
    private static int Distance(LiveChannel channel, string name)
    {
        string[] names = [channel.Login, channel.DisplayName];

        return names.Min(candidate =>
            candidate.IndexOf(name, StringComparison.OrdinalIgnoreCase) switch
            {
                0 when candidate.Length == name.Length => 0,
                0 => 1,
                > 0 => 2,
                _ => 3,
            }
        );
    }

    private static string? NullIfEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;

    [GeneratedRegex("^[a-z0-9_]{1,25}$")]
    private static partial Regex LoginPattern();
}
