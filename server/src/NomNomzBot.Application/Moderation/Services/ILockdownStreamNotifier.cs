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

namespace NomNomzBot.Application.Moderation.Services;

/// <summary>Tells the overlay pages that are already open that a lockdown started or is over.</summary>
public interface ILockdownStreamNotifier
{
    /// <summary>Drops every alert, spoken line and sound the open pages still hold.</summary>
    Task ClearAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>Loads the widgets that show a standing value again, so they show what is true now.</summary>
    Task RefreshAsync(Guid broadcasterId, CancellationToken ct = default);
}
