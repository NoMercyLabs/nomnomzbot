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

namespace NomNomzBot.Domain.Music.ValueObjects;

/// <summary>
/// The one now-playing shape for both engines (music-playback-determinism.md section 2.1). The director
/// builds it from engine reports; widgets and the REST read use it.
/// </summary>
public sealed record DirectorNowPlaying(
    EngineKind Engine,
    string? ItemId,
    string Title,
    IReadOnlyList<string> Artists,
    string? AlbumArtUrl,
    int DurationMs,
    int ProgressMs,
    bool IsPlaying,
    string? RequestedBy,
    int Volume,
    bool Muted,
    PlaybackStateKind State
)
{
    /// <summary>
    /// Builds the shape from the director state and level plus the fields an engine report carries. The item
    /// fields (id, artists) come from the director item only when it is the track the report names. Returns
    /// null when nothing is loaded: no title, or no engine to name.
    /// </summary>
    public static DirectorNowPlaying? Build(
        PlaybackState state,
        PlaybackLevel level,
        string? provider,
        string? trackUri,
        string? title,
        string? artist,
        string? albumArtUrl,
        int durationMs,
        int progressMs,
        bool isPlaying,
        string? requestedBy
    )
    {
        EngineKind? engine = state.Engine ?? EngineOf(provider);
        if (engine is null || string.IsNullOrEmpty(title))
            return null;

        PlaybackItem? item =
            state.Item is not null && state.Item.Uri == trackUri ? state.Item : null;
        IReadOnlyList<string> artists =
            item?.Artists ?? (string.IsNullOrEmpty(artist) ? [] : [artist]);

        return new(
            engine.Value,
            item?.Id,
            title,
            artists,
            albumArtUrl,
            durationMs,
            progressMs,
            isPlaying,
            string.IsNullOrEmpty(item?.RequestedBy) ? requestedBy : item.RequestedBy,
            level.Volume,
            level.Muted,
            state.Kind
        );
    }

    private static EngineKind? EngineOf(string? provider) =>
        string.IsNullOrEmpty(provider) switch
        {
            true => null,
            false => string.Equals(provider, "youtube", StringComparison.OrdinalIgnoreCase) switch
            {
                true => EngineKind.YouTube,
                false => EngineKind.Spotify,
            },
        };
}
