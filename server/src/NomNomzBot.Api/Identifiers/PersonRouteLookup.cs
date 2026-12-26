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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Api.Identifiers;

/// <summary>A person, and the account a page is about.</summary>
public sealed record PersonOnPlatform(User User, string Platform, string Id);

public static class PersonRouteLookup
{
    /// <summary>
    /// The person a page address names: an id on <paramref name="platform"/>, or our own User.Id, which stands
    /// for the person's main account. A platform's id never parses as our own.
    /// </summary>
    public static async Task<PersonOnPlatform?> FindPersonInRouteAsync(
        this IApplicationDbContext db,
        string userId,
        string platform,
        CancellationToken ct = default
    )
    {
        if (GuidUlidCodec.TryDecode(userId, out Guid personId))
        {
            User? person = await db
                .Users.AsNoTracking()
                .FirstOrDefaultAsync(user => user.Id == personId, ct);
            if (person is null || await db.MainAccountOfAsync(personId, ct) is not { } account)
                return null;
            return new(person, account.Platform, account.Id);
        }

        User? holder = await db.UsersOnPlatform(platform, userId)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);
        return holder is null ? null : new(holder, platform, userId);
    }
}
