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

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>The person behind a moderation action, as the history names them.</summary>
internal sealed record ModeratorActor(string? TwitchUserId, string? DisplayName)
{
    /// <summary>Both fields are null when the user is not known.</summary>
    public static async Task<ModeratorActor> ReadAsync(
        IApplicationDbContext db,
        Guid userId,
        CancellationToken ct
    )
    {
        User? user = await db
            .Users.AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Id == userId, ct);
        if (user is null)
            return new(null, null);

        return new(
            user.TwitchUserId,
            string.IsNullOrEmpty(user.DisplayName) switch
            {
                true => user.Username,
                false => user.DisplayName,
            }
        );
    }
}
