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
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Chat.ValueObjects;

namespace NomNomzBot.Infrastructure.Chat;

/// <summary>
/// Resolves a cheermote to its tier image from the cached Helix cheermotes (chat-decoration spec §3.4). It matches the
/// cheermote by prefix (case-insensitive), then picks the tier the cheer qualified for — the highest <c>MinBits</c> not
/// exceeding the bits cheered (cheermote images step up with the amount), falling back to the lowest tier — and returns
/// that tier's dark-theme animated image plus its colour. Cache-only: a miss or unknown prefix returns null.
/// </summary>
public sealed class ChatCheermoteResolver : ICheermoteResolver
{
    private readonly ChatSharedSetCache _sets;

    public ChatCheermoteResolver(ChatSharedSetCache sets)
    {
        _sets = sets;
    }

    public async Task<IReadOnlyList<string>> PrefixesAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        IReadOnlyList<TwitchCheermote>? cheermotes = await CachedAsync(broadcasterId, ct);
        return [.. (cheermotes ?? []).Select(cheermote => cheermote.Prefix)];
    }

    public async Task<CheermoteImage?> ResolveAsync(
        Guid broadcasterId,
        string prefix,
        int bits,
        int tier,
        CancellationToken ct = default
    )
    {
        IReadOnlyList<TwitchCheermote>? cheermotes = await CachedAsync(broadcasterId, ct);
        if (cheermotes is null)
            return null;

        TwitchCheermote? cheermote = cheermotes.FirstOrDefault(candidate =>
            string.Equals(candidate.Prefix, prefix, StringComparison.OrdinalIgnoreCase)
        );
        if (cheermote is null || cheermote.Tiers.Count == 0)
            return null;

        TwitchCheermoteTier matched =
            cheermote
                .Tiers.Where(candidate => candidate.MinBits <= bits)
                .OrderByDescending(candidate => candidate.MinBits)
                .FirstOrDefault()
            ?? cheermote.Tiers.OrderBy(candidate => candidate.MinBits).First();

        return new(matched.Images.Dark.Animated.Scales, Animated: true, matched.Color);
    }

    private Task<IReadOnlyList<TwitchCheermote>?> CachedAsync(
        Guid broadcasterId,
        CancellationToken ct
    ) =>
        _sets.GetAsync<IReadOnlyList<TwitchCheermote>>(
            ChatCheermoteCacheKeys.Channel(broadcasterId),
            ct
        );
}
