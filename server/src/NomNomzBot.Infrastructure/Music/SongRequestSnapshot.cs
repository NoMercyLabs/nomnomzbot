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

using NomNomzBot.Application.Music.Services;
using NomNomzBot.Domain.Music.Events;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Music.Playback;

namespace NomNomzBot.Infrastructure.Music;

/// <summary>
/// The one place a queued request becomes the snapshot item that widgets, scripts and templates receive.
/// Every publisher of <see cref="SongRequestQueueChangedEvent"/> and the snapshot read go through it, so the
/// payload always carries the whole track.
/// </summary>
internal static class SongRequestSnapshot
{
    public static SongRequestQueueSnapshotItem From(SongRequestEntry entry, int index) =>
        new(
            entry.TrackName,
            entry.RequestedBy,
            entry.DurationMs / 1000,
            QueueNumbering.NumberOf(index),
            entry.Code,
            entry.Artist,
            entry.Album,
            entry.ImageUrl,
            entry.TrackUri,
            ProviderOf(entry),
            entry.DurationMs,
            entry.Cost
        );

    /// <summary>The provider the request came from; read back from the track uri for a restored entry.</summary>
    public static string ProviderOf(SongRequestEntry entry) =>
        entry.Provider
        ?? EngineKinds.ForTrack(null, entry.TrackUri) switch
        {
            EngineKind.YouTube => "youtube",
            _ => "spotify",
        };
}
