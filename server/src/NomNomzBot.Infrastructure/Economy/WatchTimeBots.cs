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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>
/// The accounts that sit in a chat but do not watch: the accounts of this bot itself and well-known service
/// bots. A service bot is matched on its whole login, because a person may have a name that ends in "bot".
/// </summary>
internal static class WatchTimeBots
{
    private static readonly List<string> ServiceBotLogins =
    [
        "autoshoutbot",
        "fossabot",
        "kofistreambot",
        "moobot",
        "nightbot",
        "restreambot",
        "sery_bot",
        "soundalerts",
        "streamdjbot",
        "streamelements",
        "streamlabs",
        "tangiabot",
        "wizebot",
    ];

    /// <summary>The users among these viewers that are bots.</summary>
    public static async Task<HashSet<Guid>> AmongAsync(
        IApplicationDbContext db,
        List<Guid> viewerUserIds,
        CancellationToken ct
    )
    {
        if (viewerUserIds.Count == 0)
            return [];

        List<Guid> users = await db
            .Users.IgnoreQueryFilters()
            .Where(user =>
                viewerUserIds.Contains(user.Id)
                && (
                    ServiceBotLogins.Contains(user.UsernameNormalized)
                    || db.BotAccounts.Any(bot =>
                        bot.DeletedAt == null
                        && bot.Platform == AuthEnums.Platform.Twitch
                        && bot.BotUserId == user.TwitchUserId
                    )
                )
            )
            .Select(user => user.Id)
            .ToListAsync(ct);
        List<Guid> identities = await db
            .UserIdentities.IgnoreQueryFilters()
            .Where(identity =>
                viewerUserIds.Contains(identity.UserId)
                && (
                    ServiceBotLogins.Contains(identity.ProviderUsername.ToLower())
                    || db.BotAccounts.Any(bot =>
                        bot.DeletedAt == null
                        && bot.Platform == identity.Provider
                        && bot.BotUserId == identity.ProviderUserId
                    )
                )
            )
            .Select(identity => identity.UserId)
            .ToListAsync(ct);
        return [.. users, .. identities];
    }
}
