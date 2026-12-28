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

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>Asks the bot's own moderator list about an account on a platform.</summary>
internal static class ChannelModeratorQueries
{
    /// <summary>The refusal code of an action that may not target a moderator of the channel.</summary>
    public const string RefusalCode = "CANNOT_MODERATE_MODERATOR";

    public static async Task<bool> IsChannelModeratorAsync(
        this IApplicationDbContext db,
        Guid broadcasterId,
        string provider,
        string platformUserId,
        CancellationToken ct
    )
    {
        IQueryable<User> person = db.UsersOnPlatform(provider, platformUserId);
        return await db
            .ChannelModerators.IgnoreQueryFilters()
            .AnyAsync(
                moderator =>
                    moderator.ChannelId == broadcasterId
                    && moderator.DeletedAt == null
                    && person.Any(user => user.Id == moderator.UserId),
                ct
            );
    }
}
