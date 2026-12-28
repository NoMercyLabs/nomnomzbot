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

using NomNomzBot.Domain.Chat.ValueObjects;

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

    /// <summary>
    /// The channel that says whether an area is on: points, games and media share live on the streamer's main
    /// channel, every other area belongs to the channel the command was typed in.
    /// </summary>
    public static Guid ChannelOf(string? area, Guid callingChannelId, Guid mainChannelId) =>
        area switch
        {
            Points or Games or MediaShare => mainChannelId,
            _ => callingChannelId,
        };

    /// <summary>
    /// The kind (<see cref="BotReplyKinds"/>) of the replies of an area's commands: music and games are fun,
    /// every other area and a command without one is need-to-know.
    /// </summary>
    public static string ReplyKindOf(string? area) =>
        area switch
        {
            SongRequests or MusicPlayback or Games => BotReplyKinds.Fun,
            _ => BotReplyKinds.NeedToKnow,
        };
}
