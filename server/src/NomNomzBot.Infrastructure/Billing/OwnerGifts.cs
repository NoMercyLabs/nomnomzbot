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
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>One gift for all channels of a streamer: each channel holds its own row of the same gift.</summary>
internal static class OwnerGifts
{
    public static EntitlementGrant CopyFor(this EntitlementGrant gift, Guid channelId) =>
        new()
        {
            BroadcasterId = channelId,
            GrantedTierId = gift.GrantedTierId,
            Reason = gift.Reason,
            ExpiresAt = gift.ExpiresAt,
            IssuedAt = gift.IssuedAt,
            IssuedByAdminId = gift.IssuedByAdminId,
            InviteCodeId = gift.InviteCodeId,
        };

    /// <summary>
    /// The rows of this same gift on the owner's other channels. The moment it was given tells it apart from a
    /// gift that one of those channels got by itself.
    /// </summary>
    public static async Task<List<EntitlementGrant>> LiveCopiesOfAsync(
        this IApplicationDbContext db,
        EntitlementGrant gift,
        DateTime now,
        CancellationToken ct
    )
    {
        List<Guid> channelIds = await db.OtherChannelIdsAsync(gift.BroadcasterId, ct);
        return await db
            .EntitlementGrants.IgnoreQueryFilters()
            .WhereLive(now)
            .Where(copy =>
                channelIds.Contains(copy.BroadcasterId)
                && copy.IssuedAt == gift.IssuedAt
                && copy.GrantedTierId == gift.GrantedTierId
                && copy.Reason == gift.Reason
            )
            .ToListAsync(ct);
    }

    /// <summary>The sign-up trials that still run on this channel and on the owner's others.</summary>
    public static async Task<List<EntitlementGrant>> LiveTrialsOfOwnerAsync(
        this IApplicationDbContext db,
        Guid channelId,
        DateTime now,
        CancellationToken ct
    )
    {
        List<Guid> channelIds = await db.OtherChannelIdsAsync(channelId, ct);
        channelIds.Add(channelId);
        return await db
            .EntitlementGrants.IgnoreQueryFilters()
            .WhereLive(now)
            .Where(gift =>
                channelIds.Contains(gift.BroadcasterId)
                && gift.Reason == EntitlementGrant.SignUpTrialReason
            )
            .ToListAsync(ct);
    }

    private static async Task<List<Guid>> OtherChannelIdsAsync(
        this IApplicationDbContext db,
        Guid channelId,
        CancellationToken ct
    )
    {
        List<Channel> channels = await db.OtherChannelsOfOwnerAsync(channelId, ct);
        return [.. channels.Select(channel => channel.Id)];
    }
}
