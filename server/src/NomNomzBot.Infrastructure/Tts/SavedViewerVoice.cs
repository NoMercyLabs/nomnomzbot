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
using NomNomzBot.Domain.Tts.Entities;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Tts;

/// <summary>
/// The voice a viewer chose with this streamer. New ones are saved on the main channel; an older one can still be
/// saved on a linked channel, which a request for the main channel does not see through the tenant filter.
/// </summary>
internal static class SavedViewerVoice
{
    public static async Task<UserTtsVoice?> FindAsync(
        IApplicationDbContext db,
        Guid mainChannelId,
        string platform,
        string userId,
        CancellationToken ct
    ) =>
        await RowsOf(db, [mainChannelId], platform, userId).FirstOrDefaultAsync(ct)
        ?? (await AllAsync(db, mainChannelId, platform, userId, ct)).FirstOrDefault();

    /// <summary>Every row of the viewer with this streamer, the oldest first.</summary>
    public static async Task<List<UserTtsVoice>> AllAsync(
        IApplicationDbContext db,
        Guid mainChannelId,
        string platform,
        string userId,
        CancellationToken ct
    )
    {
        List<Guid> channelIds = await ConfigOwner.ChannelsRunningAsync(db, mainChannelId, ct);
        return await RowsOf(db, channelIds, platform, userId)
            .OrderBy(voice => voice.Id)
            .ToListAsync(ct);
    }

    private static IQueryable<UserTtsVoice> RowsOf(
        IApplicationDbContext db,
        List<Guid> channelIds,
        string platform,
        string userId
    ) =>
        db
            .UserTtsVoices.IgnoreQueryFilters()
            .Where(voice =>
                channelIds.Contains(voice.BroadcasterId)
                && voice.Provider == platform
                && voice.UserId == userId
            );
}
