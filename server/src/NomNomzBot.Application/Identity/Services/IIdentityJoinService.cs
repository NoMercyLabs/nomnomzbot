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

/// <summary>Joins the account a person just proved with the person who is signed in now.</summary>
public interface IIdentityJoinService
{
    /// <summary>
    /// An account of nobody is added to the signed-in person. An account of an older person takes the signed-in
    /// person in, only when that one is empty: then they are removed and <see cref="IdentityJoin.NewSession"/> is
    /// a session of the older person. Anything else fails with <c>TWO_ACCOUNTS</c> and changes nothing.
    /// </summary>
    Task<Result<IdentityJoin>> JoinAsync(
        Guid signedInUserId,
        ExternalIdentityProof proof,
        AuthContextDto context,
        CancellationToken cancellationToken = default
    );
}

/// <summary>The account that was added, and the new session when the person became the older one.</summary>
public sealed record IdentityJoin(UserIdentityDto Identity, AuthResultDto? NewSession = null);
