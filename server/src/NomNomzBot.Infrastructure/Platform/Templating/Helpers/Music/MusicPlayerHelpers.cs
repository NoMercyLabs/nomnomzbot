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

using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Music.ValueObjects;
using NomNomzBot.Infrastructure.Platform.Templating.Helpers.People;

namespace NomNomzBot.Infrastructure.Platform.Templating.Helpers.Music;

/// <summary>The player itself: playing or not, its state, volume, shuffle, repeat and the active provider.</summary>
internal sealed class MusicPlayerHelpers()
    : MusicHelperGroup(
        MusicRow.Custom(
            "music.now.isPlaying",
            "true",
            MusicSources.NowPlaying,
            async call => PeopleText.Flag(await call.Data.NowPlayingAsync() is { IsPlaying: true })
        ),
        MusicRow.Custom(
            "music.now.status",
            "playing",
            MusicSources.State,
            call => Task.FromResult<string?>(StatusOf(call.Data.State()))
        ),
        MusicRow.Now("music.volume", "60%", (now, _) => $"{now.Volume}%"),
        MusicRow.Now("music.shuffle", "off", (now, _) => now.ShuffleEnabled ? "on" : "off"),
        MusicRow.Now("music.repeat", "off", (now, _) => RepeatOf(now.RepeatMode)),
        MusicRow.Custom(
            "music.provider",
            "Spotify",
            MusicSources.Provider,
            async call =>
                await call.Data.ProviderAsync() switch
                {
                    { Length: > 0 } key => PeopleText.PlatformName(key),
                    _ => null,
                }
        )
    )
{
    private static string StatusOf(PlaybackStateKind kind) =>
        kind switch
        {
            PlaybackStateKind.Playing => "playing",
            PlaybackStateKind.PausedByOwner => "paused",
            PlaybackStateKind.Starting => "starting",
            PlaybackStateKind.Blocked => "blocked",
            _ => "idle",
        };

    private static string RepeatOf(MusicRepeatMode mode) =>
        mode switch
        {
            MusicRepeatMode.Track => "track",
            MusicRepeatMode.Context => "context",
            _ => "off",
        };
}
