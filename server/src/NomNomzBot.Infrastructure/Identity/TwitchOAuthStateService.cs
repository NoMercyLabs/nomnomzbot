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
using NomNomzBot.Application.Abstractions.Caching;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Cache-backed implementation of <see cref="ITwitchOAuthStateService"/>. A 256-bit random nonce keys the
/// flow payload in the shared cache (Redis in deployment) with a 10-minute TTL, and consumption removes it
/// so a nonce works exactly once.
/// </summary>
public sealed class TwitchOAuthStateService : ITwitchOAuthStateService
{
    private const string CachePrefix = "twitch:oauth:state:";
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    // A login handed to another dashboard origin is redeemed by that page's first script run, seconds later.
    private const string HandoffPrefix = "auth:web:handoff:";
    private static readonly TimeSpan HandoffTtl = TimeSpan.FromSeconds(60);

    // Twitch keeps a device code for 30 minutes.
    private const string DeviceRolePrefix = "twitch:device:role:";
    private static readonly TimeSpan DeviceRoleTtl = TimeSpan.FromMinutes(35);

    private readonly ICacheService _cache;

    public TwitchOAuthStateService(ICacheService cache) => _cache = cache;

    public async Task<string> IssueAsync(TwitchOAuthFlowState state, CancellationToken ct = default)
    {
        string nonce = WebSignInNonce.Mark(
            Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32)),
            state.Client
        );
        await _cache.SetAsync(CachePrefix + nonce, state, Ttl, ct);
        return nonce;
    }

    public async Task<TwitchOAuthFlowState?> ConsumeAsync(
        string? stateNonce,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(stateNonce))
            return null;

        string key = CachePrefix + stateNonce;
        TwitchOAuthFlowState? state = await _cache.GetAsync<TwitchOAuthFlowState>(key, ct);
        if (state is not null)
            await _cache.RemoveAsync(key, ct); // single-use
        return state;
    }

    public Task RememberDeviceRoleAsync(
        string deviceCode,
        TwitchLoginRole role,
        CancellationToken ct = default
    ) => _cache.SetAsync(DeviceRolePrefix + deviceCode, new DeviceRole(role), DeviceRoleTtl, ct);

    public async Task<TwitchLoginRole?> FindDeviceRoleAsync(
        string deviceCode,
        CancellationToken ct = default
    ) => (await _cache.GetAsync<DeviceRole>(DeviceRolePrefix + deviceCode, ct))?.Role;

    private sealed record DeviceRole(TwitchLoginRole Role);

    public async Task<string> IssueLoginHandoffAsync(
        WebLoginHandoff handoff,
        CancellationToken ct = default
    )
    {
        string code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        await _cache.SetAsync(HandoffPrefix + code, handoff, HandoffTtl, ct);
        return code;
    }

    public async Task<WebLoginHandoff?> ConsumeLoginHandoffAsync(
        string? code,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrWhiteSpace(code))
            return null;

        string key = HandoffPrefix + code;
        WebLoginHandoff? handoff = await _cache.GetAsync<WebLoginHandoff>(key, ct);
        if (handoff is not null)
            await _cache.RemoveAsync(key, ct); // single-use
        return handoff;
    }
}
