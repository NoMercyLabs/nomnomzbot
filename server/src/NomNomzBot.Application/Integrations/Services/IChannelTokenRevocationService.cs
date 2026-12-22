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
using NomNomzBot.Application.Integrations.Dtos;

namespace NomNomzBot.Application.Integrations.Services;

/// <summary>
/// The kill switch for a channel: one call takes back every token the channel has stored. Each connection is
/// revoked at its provider (best effort) and then removed locally; the legacy copies in the Services table
/// lose their tokens too. A provider that refuses never blocks the local removal.
/// </summary>
public interface IChannelTokenRevocationService
{
    Task<Result<ChannelTokenRevocationDto>> RevokeAllAsync(
        Guid broadcasterId,
        CancellationToken cancellationToken = default
    );
}
