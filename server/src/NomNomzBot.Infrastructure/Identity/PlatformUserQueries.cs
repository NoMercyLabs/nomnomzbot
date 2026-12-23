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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Finds the person behind an id a platform sent. Two platforms can hand out the same number, so the id
/// only names a person together with its platform.
/// </summary>
internal static class PlatformUserQueries
{
    public static IQueryable<User> UsersOnPlatform(
        this IApplicationDbContext db,
        string provider,
        string externalId
    )
    {
        if (provider == AuthEnums.Platform.Twitch)
            return db.Users.Where(user => user.TwitchUserId == externalId);

        return db.Users.Where(user =>
            db.UserIdentities.Any(identity =>
                identity.UserId == user.Id
                && identity.Provider == provider
                && identity.ProviderUserId == externalId
            )
        );
    }
}
