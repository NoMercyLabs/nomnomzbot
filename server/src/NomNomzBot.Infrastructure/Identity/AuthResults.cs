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

using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>The one shape every finished sign-in answers with.</summary>
internal static class AuthResults
{
    public static AuthResultDto Of(SessionTokensDto session, User user) =>
        new(
            session.AccessToken,
            session.RawRefreshToken,
            session.AccessExpiresAt,
            new(
                user.Id.ToString(),
                user.Username,
                user.DisplayName,
                user.ProfileImageUrl,
                null,
                user.CreatedAt,
                user.UpdatedAt
            )
        );
}
