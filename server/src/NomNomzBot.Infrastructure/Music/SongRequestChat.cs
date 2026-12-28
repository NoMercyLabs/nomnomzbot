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
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// The chat a song request came from: the streamer's channel on the platform of the request. The main channel
/// when the platform is unknown or the streamer has no channel there.
/// </summary>
public sealed class SongRequestChat(
    IApplicationDbContext db,
    ISongRequestQueueStore queueStore,
    IPlaybackStateReader playbackState,
    IMusicHistoryReader history,
    TimeProvider time
)
{
    /// <summary>The channel whose chat hears a notice about the request for <paramref name="trackUri"/>.</summary>
    public async Task<Guid> OfAsync(
        Guid mainChannelId,
        string trackUri,
        CancellationToken cancellationToken
    )
    {
        string? platform =
            PlatformInMemory(mainChannelId, trackUri)
            ?? await StoredPlatformAsync(mainChannelId, trackUri, cancellationToken);
        if (platform is null)
            return mainChannelId;

        List<Guid> channelIds = await ConfigOwner.ChannelsRunningAsync(
            db,
            mainChannelId,
            cancellationToken
        );
        Guid askedIn = await db
            .Channels.Where(channel =>
                channelIds.Contains(channel.Id) && channel.Provider == platform
            )
            .OrderBy(channel => channel.CreatedAt)
            .Select(channel => channel.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return askedIn == Guid.Empty ? mainChannelId : askedIn;
    }

    /// <summary>The platform of the request on its way to the player or playing, else of the waiting one.</summary>
    private string? PlatformInMemory(Guid mainChannelId, string trackUri)
    {
        string queueKey = mainChannelId.ToString();
        PlayingSongRequester? requester = PlayingRequester.Of(
            queueStore,
            playbackState.StateOf(mainChannelId),
            queueKey,
            trackUri
        );
        return requester?.Platform
            ?? queueStore
                .TryGet(queueKey)
                ?.GetSnapshot()
                .Select(queued => queued.Item)
                .FirstOrDefault(request => request.TrackUri == trackUri)
                ?.RequesterPlatform;
    }

    /// <summary>A restart empties the platform in memory; the stored request row still has it.</summary>
    private async Task<string?> StoredPlatformAsync(
        Guid mainChannelId,
        string trackUri,
        CancellationToken cancellationToken
    )
    {
        DateTime since = time.GetUtcNow().UtcDateTime - MusicService.StoredRequestWindow;
        StoredSongRequester? stored = await history.LastRequesterOfAsync(
            mainChannelId,
            trackUri,
            since,
            cancellationToken
        );
        return stored?.Platform;
    }
}
