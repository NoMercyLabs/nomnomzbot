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
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat;

/// <inheritdoc cref="IChannelGatedEmoteDetector"/>
/// <remarks>
/// Reads the channel's Twitch emote set the emote warmer caches for the live feed and the composer. Twitch emote
/// codes are case-sensitive and stand as whole words, so a word matches only on the exact code.
/// </remarks>
public sealed class ChannelGatedEmoteDetector(ICacheService cache, ITwitchIdentityResolver identity)
    : IChannelGatedEmoteDetector
{
    private static readonly HashSet<string> GatedTypes =
    [
        TwitchEmoteMapper.SubscriptionType,
        TwitchEmoteMapper.FollowerType,
        TwitchEmoteMapper.BitsTierType,
    ];

    public async Task<bool> HoldsChannelGatedEmoteAsync(
        Guid broadcasterId,
        string text,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        string? twitchChannelId = await identity.GetTwitchChannelIdAsync(
            broadcasterId,
            cancellationToken
        );
        if (string.IsNullOrEmpty(twitchChannelId))
            return false;

        IReadOnlyList<ChatEmote>? channelEmotes = await cache.GetAsync<IReadOnlyList<ChatEmote>>(
            ChatEmoteCacheKeys.Channel(EmoteProvider.Twitch, twitchChannelId),
            cancellationToken
        );
        if (channelEmotes is not { Count: > 0 })
            return false;

        HashSet<string> gatedCodes = new(
            channelEmotes
                .Where(emote => emote.Type is not null && GatedTypes.Contains(emote.Type))
                .Select(emote => emote.Code),
            StringComparer.Ordinal
        );
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(gatedCodes.Contains);
    }
}
