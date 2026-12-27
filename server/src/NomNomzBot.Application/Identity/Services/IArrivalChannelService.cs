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
using NomNomzBot.Application.Identity.Dtos;

namespace NomNomzBot.Application.Identity.Services;

/// <summary>Makes the channel of a person who signed in, on the platform they signed in with.</summary>
public interface IArrivalChannelService
{
    /// <summary>
    /// Makes the channel when the person has none there yet, and answers their arrival. Fails with
    /// <c>STREAMER_PERMISSIONS_NEEDED</c> when the sign-in did not give them, <c>TWO_ACCOUNTS</c> when another
    /// person owns the channel, and <c>CHANNEL_DELETED</c> when the person deleted it.
    /// </summary>
    Task<Result<ArrivalDto>> CreateAsync(
        Guid userId,
        CancellationToken cancellationToken = default
    );
}
