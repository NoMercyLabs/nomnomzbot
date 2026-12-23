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

/// <summary>Ends what this process's open connections may no longer do.</summary>
public interface IConnectionSweeper
{
    /// <summary>Returns how many connections or channel watches it ended or narrowed.</summary>
    Task<int> SweepAsync(CancellationToken cancellationToken);
}
