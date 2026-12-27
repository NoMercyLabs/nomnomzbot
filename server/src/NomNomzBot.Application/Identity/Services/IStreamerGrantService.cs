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

/// <summary>
/// Keeps the streamer permissions a Kick or YouTube sign-in gave: with the person while there is no channel,
/// then with the channel. A stored permission never shrinks.
/// </summary>
public interface IStreamerGrantService
{
    /// <summary>Keeps the grant of this sign-in with the person. A sign-in without a grant changes nothing.</summary>
    Task<Result> KeepAsync(
        Guid userId,
        ExternalIdentityProof proof,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// The connection that holds the streamer permissions of this account: the person's own grant, else the one
    /// a channel of theirs holds. Fails with <c>STREAMER_PERMISSIONS_NEEDED</c> when there is none.
    /// </summary>
    Task<Result<Guid>> FindConnectionAsync(
        Guid userId,
        string provider,
        string accountId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Moves the person's grant to the connection their channel uses, so one token lives in one place. A
    /// connection that holds more, or is of another account, stays as it is.
    /// </summary>
    Task<Result> HandOverAsync(
        Guid channelId,
        string provider,
        string accountId,
        CancellationToken cancellationToken = default
    );
}
