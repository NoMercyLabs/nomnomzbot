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

namespace NomNomzBot.Api.Hubs.Access;

/// <summary>Who may receive a channel's live dashboard feed: the one rule of the join and the sweep.</summary>
public interface IDashboardReadAccess
{
    /// <summary>
    /// Null when the person has no access to the channel's dashboard. Otherwise the requested event classes
    /// they may read, which can be none: the person then gets the base feed only.
    /// </summary>
    Task<IReadOnlyList<string>?> AdmitAsync(
        Guid userId,
        Guid channelId,
        IReadOnlyList<string> requestedClasses,
        CancellationToken cancellationToken = default
    );
}
