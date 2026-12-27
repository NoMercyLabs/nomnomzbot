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

namespace NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

/// <summary>
/// Takes the viewer's song requests off the queue. The music service removes each one the same way the
/// dashboard does: it refunds, skips the one that plays now, and pushes the queue change to the overlay.
/// A request carries the viewer's name, so every name the viewer is known by is tried. No undo can put the
/// songs back.
/// </summary>
public sealed class SongRequestPurge(IMusicService music, RemovedSongRequestStore removedSongs)
    : IViewerContentPurge
{
    public string Place => "song-requests";

    public bool AppliesToTimeout => true;

    public async Task<int> PurgeAsync(PurgedViewer viewer, CancellationToken ct = default)
    {
        // Read first: the queue removals below can change who the service says is playing.
        bool playsTheirs = await PlaysTheirsAsync(viewer, ct);

        int removed = 0;
        foreach (string name in viewer.Names)
            removed += await music.RemoveAllFromRequesterAsync(
                viewer.BroadcasterId.ToString(),
                name,
                ct
            );
        removedSongs.ForgetRequester(viewer.BroadcasterId.ToString(), viewer.Names);

        // The queued songs go first, so the skip cannot start another song of the same viewer.
        return removed + (playsTheirs ? await SkipPlayingSongAsync(viewer, ct) : 0);
    }

    /// <summary>The song that plays is no longer a queue row, so the queue removal never reaches it.</summary>
    private async Task<bool> PlaysTheirsAsync(PurgedViewer viewer, CancellationToken ct)
    {
        NowPlaying? playing = await music.GetNowPlayingAsync(viewer.BroadcasterId.ToString(), ct);
        return playing is { IsPlaying: true, RequestedBy: { Length: > 0 } requester }
            && viewer.Names.Contains(requester, StringComparer.OrdinalIgnoreCase);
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
