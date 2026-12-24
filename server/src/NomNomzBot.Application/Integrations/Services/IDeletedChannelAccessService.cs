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

namespace NomNomzBot.Application.Integrations.Services;

/// <summary>
/// Ends every access a deleted channel had, and remembers what was on so a restore can say what to connect
/// again. Nothing here stops the delete: a service that does not answer is logged.
/// </summary>
public interface IDeletedChannelAccessService
{
    /// <summary>Unsubscribes the channel's events, then disconnects all its accounts.</summary>
    Task EndAsync(Guid broadcasterId);

    /// <summary>
    /// What the delete disconnected, minus the services that are connected again since, for example by a
    /// sign-in. Forgets the list.
    /// </summary>
    Task<IReadOnlyList<string>> TakeAccountsToReconnectAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}
