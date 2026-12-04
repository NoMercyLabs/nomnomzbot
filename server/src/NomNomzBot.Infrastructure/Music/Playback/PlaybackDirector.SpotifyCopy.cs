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

using NomNomzBot.Domain.Music.ValueObjects;

namespace NomNomzBot.Infrastructure.Music.Playback;

/// <summary>
/// Stoney, 2026-12-04: "the queue is stuck". Spotify played a lined-up request as another copy of the same song
/// (another id), so the director never saw its request play and waited for it through every later song. A Spotify
/// report of such a copy is read as the request it stands for, before any state sees it.
/// </summary>
public sealed partial class PlaybackDirector
{
    /// <summary>The id Spotify last played for a request under another id, and the request's own id.</summary>
    private (string Played, string Requested)? _copy;

    private PlaybackInput AsRequestedCopy(PlaybackInput input) =>
        input switch
        {
            EngineReport { Engine: EngineKind.Spotify } report => AsRequestedCopy(report),
            TrackEnded { Engine: EngineKind.Spotify } ended
                when _copy is { } copy && ended.Uri == copy.Played => ended with
            {
                Uri = copy.Requested,
            },
            _ => input,
        };

    /// <summary>A report that names a copy of a request names the request; one naming a request itself stays.</summary>
    private EngineReport AsRequestedCopy(EngineReport report)
    {
        List<PlaybackItem> requests = [.. SpotifyRequests()];
        if (requests.Any(item => item.Uri == report.Uri))
            return report;

        PlaybackItem? request = requests.FirstOrDefault(item =>
            item.IsOtherCopy(report.Uri, report.Title, report.DurationMs)
        );
        if (request is null)
            return report;

        _copy = (report.Uri, request.Uri);

        return report with
        {
            Uri = request.Uri,
        };
    }

    /// <summary>The Spotify request that plays or starts now, then every queued Spotify request.</summary>
    private IEnumerable<PlaybackItem> SpotifyRequests()
    {
        if (State.Item is { Engine: EngineKind.Spotify } current)
            yield return current;

        foreach (PlaybackItem item in _queue.Snapshot)
            if (item.Engine == EngineKind.Spotify)
                yield return item;
    }

    /// <summary>
    /// The request left Spotify's queue without a report of it playing: the line-up is forgotten, so the next
    /// start sends it to Spotify again instead of waiting for it forever.
    /// </summary>
    private void ForgetLineUp(PlaybackItem item)
    {
        _queuedAhead.Remove(item.Id);
        if (_linedUpId == item.Id)
            _linedUpId = null;
    }
}
