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
/// Tells the provider itself to kill a stored token (OAuth revocation, RFC 7009), so a disconnect takes the
/// grant back at the provider and not only out of our vault. Best effort: a failure is logged and returned,
/// and the caller still removes the token locally. Call it BEFORE the vault revoke, while the token can still
/// be read. Twitch, Discord, Kick and Google (YouTube) have a revoke endpoint; Spotify, Patreon, Shopify and
/// Treatstream document none, so for them the call is a successful no-op.
/// </summary>
public interface IProviderTokenRevocationService
{
    /// <summary>False when the provider has no revoke endpoint: only the account owner can end the access there.</summary>
    bool CanRevokeAtProvider(string provider);

    Task<Result> RevokeAtProviderAsync(
        Guid broadcasterId,
        Guid connectionId,
        string provider,
        CancellationToken cancellationToken = default
    );
}
