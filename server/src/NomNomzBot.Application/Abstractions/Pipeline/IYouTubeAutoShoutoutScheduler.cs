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

namespace NomNomzBot.Application.Abstractions.Pipeline;

/// <summary>
/// The YouTube twin of <see cref="IAutoShoutoutScheduler"/>: a YouTube viewer who is a known NomNomzBot
/// streamer gets the same timed shoutout, sent as a YouTube chat line with their channel link. It never
/// calls the Twitch shoutout API.
/// </summary>
public interface IYouTubeAutoShoutoutScheduler
{
    /// <summary>Records a YouTube chatter as pending when they are an enabled streamer and the channel has the setting on.</summary>
    Task TryEnqueueAsync(
        Guid broadcasterId,
        string youTubeChannelId,
        string displayName,
        CancellationToken cancellationToken
    );

    /// <summary>Sends every pending shoutout that passed all of its gates.</summary>
    Task ProcessDueAsync(CancellationToken cancellationToken);
}
