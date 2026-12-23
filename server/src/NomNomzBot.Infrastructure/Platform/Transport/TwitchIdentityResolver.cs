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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Platform.Transport;

/// <summary>
/// EF-backed <see cref="ITwitchIdentityResolver"/>. Reads the <c>Channels.TwitchChannelId</c> /
/// <c>Users.TwitchUserId</c> indexed attribute columns to translate between internal tenant/user
/// <see cref="Guid"/> keys and the external Twitch string ids. This is the single seam that enforces
/// the invariant "Twitch never receives a Guid": every transport call resolves through here first.
/// Queries ignore the tenant query filter (<see cref="QueryTrackingBehavior.NoTracking"/> +
/// <c>IgnoreQueryFilters</c>) because resolution runs in ambient-tenant-free contexts (EventSub / IRC
/// hosted services) and must find the channel regardless of which tenant is currently set.
/// </summary>
public sealed class TwitchIdentityResolver : ITwitchIdentityResolver
{
    private readonly IApplicationDbContext _db;

    public TwitchIdentityResolver(IApplicationDbContext db)
    {
        _db = db;
    }

    public async Task<string?> GetTwitchChannelIdAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    )
    {
        // A channel that disconnected Twitch has no Twitch side: no chat, no events, no calls.
        if (broadcasterId == Guid.Empty || await IsTwitchDisconnectedAsync(broadcasterId, ct))
            return null;

        try
        {
            return await _db
                .Channels.IgnoreQueryFilters()
                .Where(c => c.Id == broadcasterId)
                .Select(c => c.TwitchChannelId)
                .FirstOrDefaultAsync(ct);
        }
        catch when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    private async Task<bool> IsTwitchDisconnectedAsync(Guid broadcasterId, CancellationToken ct)
    {
        try
        {
            return await _db
                .IntegrationConnections.IgnoreQueryFilters()
                .AnyAsync(
                    c =>
                        c.BroadcasterId == broadcasterId
                        && c.Provider == AuthEnums.IntegrationProvider.Twitch
                        && c.Status == AuthEnums.IntegrationStatus.Revoked
                        && c.DeletedAt == null,
                    ct
                );
        }
        catch when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    public async Task<Guid?> GetBroadcasterIdAsync(
        string twitchChannelId,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrEmpty(twitchChannelId))
            return null;

        try
        {
            Guid id = await _db
                .Channels.IgnoreQueryFilters()
                .Where(c => c.TwitchChannelId == twitchChannelId)
                .Select(c => c.Id)
                .FirstOrDefaultAsync(ct);

            return id == Guid.Empty ? null : id;
        }
        catch when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task<Guid?> GetBroadcasterIdByNameAsync(
        string channelName,
        CancellationToken ct = default
    )
    {
        if (string.IsNullOrEmpty(channelName))
            return null;

        string normalized = channelName.TrimStart('#').ToLowerInvariant();

        try
        {
            Guid id = await _db
                .Channels.IgnoreQueryFilters()
                .Where(c =>
                    c.Provider == AuthEnums.Platform.Twitch && c.Name.ToLower() == normalized
                )
                .Select(c => c.Id)
                .FirstOrDefaultAsync(ct);

            return id == Guid.Empty ? null : id;
        }
        catch when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    public async Task<string?> GetTwitchUserIdAsync(Guid userId, CancellationToken ct = default)
    {
        if (userId == Guid.Empty)
            return null;

        try
        {
            // Primary path: the Guid is a User.Id.
            string? twitchUserId = await _db
                .Users.IgnoreQueryFilters()
                .Where(u => u.Id == userId)
                .Select(u => u.TwitchUserId)
                .FirstOrDefaultAsync(ct);

            if (twitchUserId is not null)
                return twitchUserId;

            // Secondary path: callers that hold a Channel.Id (broadcasterId from the JWT) rather than
            // a User.Id — resolve via the channel's owner. This happens in endpoints like
            // GET /channels/moderated where the controller passes the broadcaster_id claim (Channel.Id)
            // for token-scope lookup, but the same Guid must also resolve to the Twitch user_id for the
            // Helix query parameter. The fallback makes both work with a single Guid.
            return await _db
                .Channels.IgnoreQueryFilters()
                .Where(c => c.Id == userId)
                .Select(c => c.User.TwitchUserId)
                .FirstOrDefaultAsync(ct);
        }
        catch when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }
}
