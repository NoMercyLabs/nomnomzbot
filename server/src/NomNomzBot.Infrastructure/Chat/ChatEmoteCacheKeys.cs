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

using System.Security.Cryptography;
using System.Text;
using NomNomzBot.Domain.Chat.Enums;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// The cache-key scheme for the chat-decoration third-party emote sets (chat-decoration spec §7). Shared by the reader
/// (<c>ThirdPartyEmoteAdapter</c>) and the refresh worker so both agree on the exact key. The provider token is a stable
/// lowercase string that must never change once data has been cached under it.
/// </summary>
internal static class ChatEmoteCacheKeys
{
    /// <summary>
    /// A fingerprint of the cached <see cref="ChatEmote"/> fields. A build that adds or changes a field reads under new
    /// keys, so it never takes a list an older build cached without that field: on 2026-10-14 lists cached before the
    /// owner field existed tagged every Twitch emote as global.
    /// </summary>
    public static readonly string EmoteShape = ShapeOf(typeof(ChatEmote));

    /// <summary>A short hash of a record's property names and types.</summary>
    public static string ShapeOf(Type type)
    {
        IEnumerable<string> fields = type.GetProperties()
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => $"{p.Name}:{p.PropertyType.FullName}");
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(',', fields)));
        return Convert.ToHexStringLower(hash)[..8];
    }

    /// <summary><c>chat:emotes:{shape}:{provider}:global</c> — a provider's global emote set (every channel).</summary>
    public static string Global(EmoteProvider provider) =>
        $"chat:emotes:{EmoteShape}:{Token(provider)}:global";

    /// <summary><c>chat:emotes:{shape}:{provider}:channel:{broadcasterId}</c> — a provider's per-channel emote set.</summary>
    public static string Channel(EmoteProvider provider, string twitchBroadcasterId) =>
        $"chat:emotes:{EmoteShape}:{Token(provider)}:channel:{twitchBroadcasterId}";

    /// <summary>
    /// <c>chat:emotes:twitch:user:{twitchUserId}:channel:{viewedTwitchChannelId}</c> — the signed-in user's Twitch
    /// emotes as Get User Emotes returns them for one viewed channel (a channel's follower emotes come back only
    /// for the channel passed as broadcaster_id, so each channel has its own list). Keyed to the resolved Twitch
    /// user id, so one user's subscription emotes never leak into another user's composer. A null channel is the
    /// list fetched with no channel at all.
    /// </summary>
    public static string TwitchUser(string twitchUserId, string? viewedTwitchChannelId) =>
        $"chat:emotes:{EmoteShape}:twitch:user:{twitchUserId}:channel:{viewedTwitchChannelId ?? "none"}";

    /// <summary><c>{setKey}:fetched-at</c> — when a stored set was last read from its source.</summary>
    public static string FetchedAt(string setKey) => $"{setKey}:fetched-at";

    /// <summary>
    /// <c>chat:emotes:twitch:owner:{twitchUserId}</c> — a Twitch emote owner's login and display name, fetched once per
    /// owner by the warm path so chat decoration never calls Helix.
    /// </summary>
    public static string TwitchOwner(string twitchUserId) =>
        $"chat:emotes:twitch:owner:{twitchUserId}";

    /// <summary>The stable lowercase token a provider is cached under (7TV is "7tv", matching the provider's own naming).</summary>
    public static string Token(EmoteProvider provider) =>
        provider switch
        {
            EmoteProvider.Bttv => "bttv",
            EmoteProvider.Ffz => "ffz",
            EmoteProvider.SevenTv => "7tv",
            _ => provider.ToString().ToLowerInvariant(),
        };
}
