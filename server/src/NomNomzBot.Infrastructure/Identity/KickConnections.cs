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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Domain.Integrations.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The stored connections that may act for a Kick channel. The dashboard stores a connection on the channel it
/// is opened for, normally the streamer's main channel, so a row there counts too. The channel's own row wins.
/// </summary>
internal static class KickConnections
{
    /// <summary>The streamer's own Kick account; the sign-in row (no channel) comes last.</summary>
    public static async Task<IntegrationConnection?> StreamerAsync(
        IApplicationDbContext db,
        Guid channelId,
        string accountId,
        CancellationToken ct
    )
    {
        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, channelId, ct);
        return await Live(db, AuthEnums.IntegrationProvider.Kick)
            .Where(connection =>
                connection.ProviderAccountId == accountId
                && (
                    connection.BroadcasterId == channelId
                    || connection.BroadcasterId == mainChannelId
                    || connection.BroadcasterId == null
                )
            )
            .OrderByDescending(connection => connection.BroadcasterId == channelId)
            .ThenByDescending(connection => connection.BroadcasterId != null)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>The Kick bot the streamer signed in.</summary>
    public static async Task<IntegrationConnection?> OwnBotAsync(
        IApplicationDbContext db,
        Guid channelId,
        CancellationToken ct
    )
    {
        Guid mainChannelId = await ConfigOwner.ResolveAsync(db, channelId, ct);
        return await Live(db, AuthEnums.IntegrationProvider.KickBot)
            .Where(connection =>
                connection.BroadcasterId == channelId || connection.BroadcasterId == mainChannelId
            )
            .OrderByDescending(connection => connection.BroadcasterId == channelId)
            .FirstOrDefaultAsync(ct);
    }

    private static IQueryable<IntegrationConnection> Live(
        IApplicationDbContext db,
        string provider
    ) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(connection =>
                connection.Provider == provider
                && connection.Status != AuthEnums.IntegrationStatus.Revoked
                && connection.DeletedAt == null
            );
}
