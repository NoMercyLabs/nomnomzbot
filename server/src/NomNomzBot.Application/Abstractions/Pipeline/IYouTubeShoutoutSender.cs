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

namespace NomNomzBot.Application.Abstractions.Pipeline;

/// <summary>A YouTube channel to shout out: its channel id and the name shown in chat.</summary>
public sealed record YouTubeShoutoutTarget(string ChannelId, string DisplayName);

/// <summary>
/// The one place a shoutout for a YouTube channel is sent: a YouTube chat line with the channel link, plus the
/// same cooldown records a Twitch shoutout leaves. It never calls the Twitch shoutout API.
/// </summary>
public interface IYouTubeShoutoutSender
{
    /// <summary>
    /// Finds the YouTube channel a shoutout request names. A channel id (<c>UC…</c>) always counts. A name counts
    /// only when <paramref name="nameMeansYouTube"/> is set, and must match a known YouTube channel of the bot.
    /// </summary>
    Task<YouTubeShoutoutTarget?> ResolveAsync(
        string nameOrId,
        bool nameMeansYouTube,
        CancellationToken cancellationToken
    );

    /// <summary>
    /// Sends the shoutout line to the channel's YouTube chat and records it. The text is
    /// <paramref name="templateOverride"/> when it is not blank, else the sending channel's own shoutout text.
    /// </summary>
    Task<Result> SendAsync(
        Guid broadcasterId,
        YouTubeShoutoutTarget target,
        string templateOverride,
        CancellationToken cancellationToken
    );
}
