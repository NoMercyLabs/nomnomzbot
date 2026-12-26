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

namespace NomNomzBot.Application.Contracts.Kick;

/// <summary>
/// The one path to a Kick channel's tokens. An expiring token is refreshed first, and the new pair is stored.
/// Both answers are null when the channel is not a Kick channel, has no such connection, or the refresh fails
/// (marked on the connection, so the dashboard asks for a new sign-in).
/// </summary>
public interface IKickAccessTokenProvider
{
    /// <summary>The streamer's own Kick account.</summary>
    Task<KickAccess?> GetAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    /// <summary>The streamer's own bot. Never the streamer's account in its place.</summary>
    Task<KickAccess?> GetOwnBotAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}

/// <summary>A usable Kick token, and the Kick account id of the channel it acts in (never of the bot).</summary>
public sealed record KickAccess(string AccessToken, long BroadcasterUserId);
