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

namespace NomNomzBot.Domain.Platform;

/// <summary>
/// A row that carries a bridge connect token (OBS and VTS). The token is matched by its SHA-256 hash; after a
/// rotate the previous hash keeps working until <see cref="PreviousBridgeTokenExpiresAt"/>.
/// </summary>
public interface IBridgeTokenHolder
{
    /// <summary>The plain token of rows made before the hash. Only the startup backfill reads it; a later migration empties it.</summary>
    string? BridgeToken { get; set; }

    /// <summary>Lowercase hex SHA-256 of the current token.</summary>
    string? BridgeTokenHash { get; set; }

    /// <summary>Lowercase hex SHA-256 of the token before the last rotate.</summary>
    string? PreviousBridgeTokenHash { get; set; }

    /// <summary>When the previous token stops working (UTC).</summary>
    DateTime? PreviousBridgeTokenExpiresAt { get; set; }
}
