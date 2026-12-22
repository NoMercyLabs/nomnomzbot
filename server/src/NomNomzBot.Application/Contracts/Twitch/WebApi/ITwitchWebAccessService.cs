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

namespace NomNomzBot.Application.Contracts.Twitch.WebApi;

/// <summary>
/// The channel owner's opt-in to Twitch's web API: their Twitch web session token, stored encrypted in the
/// token vault. The token is write-only: nothing here ever returns it.
/// </summary>
public interface ITwitchWebAccessService
{
    Task<Result<TwitchWebAccessDto>> GetAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );

    /// <summary>Stores the token, forgets every old capability state, and probes each capability once.</summary>
    Task<Result<TwitchWebAccessDto>> SaveTokenAsync(
        Guid broadcasterId,
        Guid ownerUserId,
        string token,
        CancellationToken cancellationToken = default
    );

    /// <summary>Removes the token and every capability state.</summary>
    Task<Result<TwitchWebAccessDto>> RemoveTokenAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}
