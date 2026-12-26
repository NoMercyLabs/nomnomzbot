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

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// What the running bot still holds or does for a person outside the database. An erasure stops it before its
/// transaction starts, because a rollback cannot bring it back; a failed erasure runs it again.
/// </summary>
public interface IPersonLiveWork
{
    /// <summary>The table its counts belong to.</summary>
    string Table { get; }

    /// <summary>How many rows <see cref="StopAsync"/> would remove now.</summary>
    Task<int> CountAsync(Guid personId, CancellationToken cancellationToken);

    /// <summary>Stops it and returns how many rows went. A second call after a failure must not repeat a refund.</summary>
    Task<int> StopAsync(Guid personId, CancellationToken cancellationToken);
}
