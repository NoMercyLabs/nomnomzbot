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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The Twitch bot a channel connected itself. While a channel has one, no other account speaks there,
/// also when the sign-in of that bot stopped working.
/// </summary>
internal static class ChannelOwnBots
{
    public static IQueryable<BotAccount> Of(IApplicationDbContext db, Guid broadcasterId) =>
        db
            .ChannelBotAuthorizations.IgnoreQueryFilters()
            .Where(authorization =>
                authorization.BroadcasterId == broadcasterId
                && authorization.IsActive
                && authorization.DeletedAt == null
            )
            .Join(
                db.BotAccounts.IgnoreQueryFilters(),
                authorization => authorization.BotAccountId,
                bot => bot.Id,
                (_, bot) => bot
            )
            .Where(bot =>
                bot.IsActive
                && bot.DeletedAt == null
                && bot.Platform == AuthEnums.Platform.Twitch
                && bot.IdentityType == AuthEnums.BotIdentityType.Custom
            );
}
