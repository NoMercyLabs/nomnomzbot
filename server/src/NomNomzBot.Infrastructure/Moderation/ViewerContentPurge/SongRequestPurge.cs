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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Infrastructure.Music;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// Takes the viewer's song requests off the queue. The music service removes each one the same way the
/// dashboard does: it refunds, skips the one that plays now, and pushes the queue change to the overlay.
/// The stored person decides whose request it is; a request without one matches on a name of the viewer. No
/// undo can put the songs back.
/// </summary>
public sealed class SongRequestPurge(
    IMusicService music,
    RemovedSongRequestStore removedSongs,
    MainChannel mainChannel
) : IViewerContentPurge
{
    public string Place => "song-requests";

    public bool AppliesToTimeout => true;

    public async Task<int> PurgeAsync(PurgedViewer viewer, CancellationToken ct = default)
    {
        string channel = viewer.BroadcasterId.ToString();
        SongRequester requester = new(
            await music.FindRequesterAsync(viewer.Provider, viewer.UserId, ct),
            viewer.Names
        );

        // Read first: the queue removals below can change who the service says is playing.
        bool playsTheirs = await PlaysTheirsAsync(channel, requester, ct);

        int removed = await music.RemoveRequestsOfAsync(channel, requester, ct);
        // The queue and its removed songs live under the main channel.
        removedSongs.ForgetRequester(mainChannel.InMemory(channel), requester);

        // The queued songs go first, so the skip cannot start another song of the same viewer.
        return removed + (playsTheirs ? await SkipPlayingSongAsync(viewer, ct) : 0);
    }

    /// <summary>The song that plays is no longer a queue row, so the queue removal never reaches it.</summary>
    private async Task<bool> PlaysTheirsAsync(
        string channel,
        SongRequester requester,
        CancellationToken ct
    )
    {
        NowPlaying? playing = await music.GetNowPlayingAsync(channel, ct);
        return playing is { IsPlaying: true }
            && requester.Asked(playing.RequesterUserId, playing.RequestedBy);
    }

    private async Task<int> SkipPlayingSongAsync(PurgedViewer viewer, CancellationToken ct)
    {
        Result skipped = await music.SkipAsync(
            viewer.BroadcasterId.ToString(),
            viewer.ModeratorUserId,
            viewer.Provider,
            ct
        );
        return skipped.IsSuccess ? 1 : 0;
    }
}
