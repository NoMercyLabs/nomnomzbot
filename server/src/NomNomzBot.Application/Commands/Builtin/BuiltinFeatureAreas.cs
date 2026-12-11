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

namespace NomNomzBot.Application.Commands.Builtin;

/// <summary>The feature-area keys a built-in may carry (<see cref="IBuiltinCommand.FeatureArea"/>).</summary>
public static class BuiltinFeatureAreas
{
    public const string SongRequests = "song_requests";
    public const string MusicPlayback = "music_playback";
    public const string Tts = "tts";
    public const string MediaShare = "media_share";
    public const string Games = "games";
    public const string Discord = "discord";
    public const string Points = "points";
}
