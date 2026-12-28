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

namespace NomNomzBot.Application.Integrations.Services;

/// <summary>
/// The streaming platforms of a channel (Twitch, YouTube, Kick). A streamer may disconnect any of them, as
/// long as one other platform stays connected.
/// </summary>
public interface IStreamingPlatformService
{
    /// <summary>
    /// Runs before <paramref name="provider"/> loses its login. Refuses with <c>LAST_PLATFORM</c> when it is the
    /// only connected platform. For Twitch it also ends the event subscriptions, which needs the login that the
    /// disconnect is about to remove. Discord is refused with <c>DISCORD_ON_MAIN_CHANNEL</c> while the main
    /// channel of a linked one holds the server. Any other provider passes.
    /// </summary>
    Task<Result> PrepareDisconnectAsync(
        Guid broadcasterId,
        string provider,
        CancellationToken cancellationToken = default
    );
}
