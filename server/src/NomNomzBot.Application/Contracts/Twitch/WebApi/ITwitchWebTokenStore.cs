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
/// The owner's Twitch web session token in the token vault, as its own provider kind per channel. Every
/// read goes through the vault, so its read log records who read it.
/// </summary>
public interface ITwitchWebTokenStore
{
    Task<bool> HasTokenAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    Task<Result> SaveAsync(
        Guid broadcasterId,
        Guid ownerUserId,
        string token,
        CancellationToken cancellationToken = default
    );

    Task<Result> RemoveAsync(Guid broadcasterId, CancellationToken cancellationToken = default);

    /// <summary>The token for an outbound call. Only the web-API gateway calls this.</summary>
    Task<Result<string>> ReadAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}
