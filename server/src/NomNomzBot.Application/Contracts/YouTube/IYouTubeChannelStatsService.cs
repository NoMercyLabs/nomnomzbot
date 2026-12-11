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

namespace NomNomzBot.Application.Contracts.YouTube;

/// <summary>
/// The public numbers of the streamer's own YouTube channel, read with the streamer's grant
/// (<c>channels.list part=statistics&amp;mine=true</c>). A YouTube subscriber is to YouTube what a follower is
/// to Twitch.
/// </summary>
public interface IYouTubeChannelStatsService
{
    /// <summary>
    /// The number of channel subscribers, kept for a few minutes. A channel that hides its count, is not
    /// connected, or cannot be read is a failure, so a caller shows no number instead of a zero.
    /// </summary>
    Task<Result<int>> GetSubscriberCountAsync(Guid broadcasterId, CancellationToken ct = default);
}

/// <summary>The failure codes of <see cref="IYouTubeChannelStatsService"/> a caller can tell apart.</summary>
public static class YouTubeChannelStatsErrors
{
    /// <summary>The channel has no YouTube connection.</summary>
    public const string NotConnected = "NOT_CONNECTED";

    /// <summary>The streamer hides the subscriber count on YouTube.</summary>
    public const string Hidden = "SUBSCRIBER_COUNT_HIDDEN";
}
