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

using NomNomzBot.Application.Integrations.Dtos;

namespace NomNomzBot.Application.Integrations.Services;

/// <summary>
/// Decides the state of every sign-in of a channel. The integrations list and the integrations status both read
/// it, so a page never contradicts another one.
/// </summary>
public interface IConnectionStateService
{
    /// <summary>The state per provider key, for every provider a channel can sign in to.</summary>
    Task<IReadOnlyDictionary<string, ConnectionStateDto>> GetStatesAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}
