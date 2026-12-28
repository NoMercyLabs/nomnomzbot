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
using NomNomzBot.Domain.ViewerData.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.ViewerData;

/// <summary>
/// The saved viewer data of one streamer. New values go to the main channel (D1); a value saved on a linked chat
/// before that stays readable until the main channel has its own. Values of two channels are never added up.
/// </summary>
internal static class StreamerViewerData
{
    /// <summary>Every live value of the streamer's channels, whichever of them the request selected.</summary>
    public static IQueryable<ViewerDatum> LiveIn(
        IApplicationDbContext db,
        IReadOnlyCollection<Guid> channels
    ) =>
        db
            .ViewerData.IgnoreQueryFilters()
            .Where(datum => channels.Contains(datum.BroadcasterId) && datum.DeletedAt == null);

    /// <summary>
    /// The values of one viewer by key: the one of the main channel, else the linked one changed last.
    /// </summary>
    /// <param name="db">The database.</param>
    /// <param name="broadcasterId">Any channel of the streamer.</param>
    /// <param name="viewerUserId">The viewer.</param>
    /// <param name="keys">Only these keys; null for all.</param>
    /// <param name="ct">Stops the read.</param>
    public static async Task<Dictionary<string, string>> OfViewerAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        Guid viewerUserId,
        IReadOnlyCollection<string>? keys,
        CancellationToken ct
    )
    {
        List<Guid> channels = await ConfigOwner.ChannelsOnStreamAsync(db, broadcasterId, ct);
        IQueryable<ViewerDatum> saved = LiveIn(db, channels)
            .AsNoTracking()
            .Where(datum => datum.ViewerUserId == viewerUserId);
        if (keys is not null)
            saved = saved.Where(datum => keys.Contains(datum.Key));

        List<ViewerDatum> rows = await saved.ToListAsync(ct);
        Guid mainChannelId = channels[0];
        return rows.OrderByDescending(datum => datum.BroadcasterId == mainChannelId)
            .ThenByDescending(datum => datum.UpdatedAt)
            .DistinctBy(datum => datum.Key)
            .OrderBy(datum => datum.Key, StringComparer.Ordinal)
            .ToDictionary(
                datum => datum.Key,
                datum => datum.Value,
                StringComparer.OrdinalIgnoreCase
            );
    }
}
