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
using NomNomzBot.Application.Abstractions.Transport;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Platform.Transport.Helix;

/// <summary>
/// EF-backed <see cref="ITwitchBotIdentity"/>: the <c>ProviderAccountId</c> of the shared platform bot
/// connection (Provider <c>twitch_bot</c>, no broadcaster).
/// </summary>
public sealed class TwitchBotIdentity(IApplicationDbContext db) : ITwitchBotIdentity
{
    private const string BotProvider = AuthEnums.IntegrationProvider.Twitch + "_bot";

    public Task<string?> GetBotTwitchUserIdAsync(CancellationToken ct = default) =>
        db
            .IntegrationConnections.IgnoreQueryFilters()
            .Where(connection =>
                connection.Provider == BotProvider
                && connection.BroadcasterId == null
                && connection.DeletedAt == null
            )
            .Select(connection => connection.ProviderAccountId)
            .FirstOrDefaultAsync(ct);
}
