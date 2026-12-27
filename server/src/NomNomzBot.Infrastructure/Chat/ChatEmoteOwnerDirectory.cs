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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Names the Twitch channels that own emotes: login, display name and profile image. It reads the owner cache the
/// emote warmer fills (<see cref="ChatEmoteCacheKeys.TwitchOwner"/>) and looks up only the misses, all of them in
/// batched Get Users calls (100 ids per call), never one call per emote. A failed lookup leaves that owner out, so
/// the caller keeps the bare id.
/// </summary>
public sealed class ChatEmoteOwnerDirectory
{
    private const int GetUsersBatchSize = 100;
    private static readonly TimeSpan OwnerTtl = TimeSpan.FromHours(24);
    private static readonly TimeSpan NamelessTtl = TimeSpan.FromHours(1);

    private readonly ChatSharedSetCache _cache;
    private readonly ITwitchUsersApi _users;
    private readonly ILogger<ChatEmoteOwnerDirectory> _logger;

    public ChatEmoteOwnerDirectory(
        ChatSharedSetCache cache,
        ITwitchUsersApi users,
        ILogger<ChatEmoteOwnerDirectory> logger
    )
    {
        _cache = cache;
        _users = users;
        _logger = logger;
    }

    /// <summary>Returns the known owners keyed by Twitch user id. An id that could not be resolved is absent.</summary>
    public async Task<IReadOnlyDictionary<string, ChatEmoteOwner>> ResolveAsync(
        IEnumerable<string> twitchUserIds,
        CancellationToken ct = default
    )
    {
        Dictionary<string, ChatEmoteOwner> owners = new(StringComparer.Ordinal);
        List<string> misses = [];

        // Turbo emotes carry the owner "twitch" and global ones "0"; one id that is no account makes Twitch reject the
        // whole batch.
        foreach (
            string id in twitchUserIds
                .Distinct(StringComparer.Ordinal)
                .Where(id => id.Length > 0 && id != "0" && id.All(char.IsAsciiDigit))
        )
        {
            ChatEmoteOwner? cached = await _cache.GetAsync<ChatEmoteOwner>(
                ChatEmoteCacheKeys.TwitchOwner(id),
                ct
            );
            if (cached is not null)
                owners[id] = cached;
            else
                misses.Add(id);
        }

        foreach (string[] batch in misses.Chunk(GetUsersBatchSize))
            await LookUpBatchAsync(batch, owners, ct);

        return owners;
    }

    private async Task LookUpBatchAsync(
        string[] ids,
        Dictionary<string, ChatEmoteOwner> owners,
        CancellationToken ct
    )
    {
        Result<IReadOnlyList<TwitchUser>> found = await _users.GetUsersByIdsAsync(ids, ct);
        if (found.IsFailure)
        {
            _logger.LogDebug(
                "Twitch emote owners ({Count}) could not be looked up: {Error}",
                ids.Length,
                found.ErrorMessage
            );
            return;
        }

        foreach (TwitchUser user in found.Value)
        {
            ChatEmoteOwner owner = new(
                user.Id,
                user.Login,
                user.DisplayName,
                $"https://www.twitch.tv/{user.Login}",
                string.IsNullOrEmpty(user.ProfileImageUrl) ? null : user.ProfileImageUrl
            );
            owners[user.Id] = owner;
            await _cache.SetAsync(ChatEmoteCacheKeys.TwitchOwner(user.Id), owner, OwnerTtl, ct);
        }

        // A closed account has no name. It is remembered as that, or every line with its emote would ask again.
        foreach (string id in ids.Where(id => !owners.ContainsKey(id)))
            await _cache.SetAsync(
                ChatEmoteCacheKeys.TwitchOwner(id),
                new ChatEmoteOwner(id, null, null),
                NamelessTtl,
                ct
            );
    }
}
