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
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Platform;

/// <summary>
/// One streamer owns one channel per platform. Where a single one has to stand for the streamer, it is the
/// Twitch channel, then the oldest.
/// </summary>
internal static class OwnedChannels
{
    public static IOrderedQueryable<Channel> OwnedBy(
        this IQueryable<Channel> channels,
        Guid ownerUserId
    ) => channels.Where(c => c.OwnerUserId == ownerUserId).MainFirst();

    public static IOrderedQueryable<Channel> MainFirst(this IQueryable<Channel> channels) =>
        channels
            .OrderByDescending(c => c.Provider == AuthEnums.Platform.Twitch)
            .ThenBy(c => c.CreatedAt)
            .ThenBy(c => c.Id);

    /// <summary>
    /// The owner's other channels, main first. Deleted ones too: a restore must not bring back an old plan or
    /// lift a suspension.
    /// </summary>
    public static async Task<List<Channel>> OtherChannelsOfOwnerAsync(
        this IApplicationDbContext db,
        Guid channelId,
        CancellationToken cancellationToken
    )
    {
        Guid ownerUserId = await db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.Id == channelId)
            .Select(c => c.OwnerUserId)
            .FirstOrDefaultAsync(cancellationToken);
        if (ownerUserId == Guid.Empty)
            return [];

        return await db
            .Channels.IgnoreQueryFilters()
            .Where(c => c.Id != channelId)
            .OwnedBy(ownerUserId)
            .ToListAsync(cancellationToken);
    }

    /// <summary>The channel a plain Twitch sign-in of its owner opens; null when none is onboarded.</summary>
    public static Task<Guid?> TwitchSignInChannelAsync(
        this IQueryable<Channel> channels,
        Guid ownerUserId,
        CancellationToken cancellationToken
    ) =>
        channels
            .IgnoreQueryFilters()
            .Where(c =>
                c.Provider == AuthEnums.Platform.Twitch && c.IsOnboarded && c.DeletedAt == null
            )
            .OwnedBy(ownerUserId)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);
}
