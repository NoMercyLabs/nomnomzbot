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
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Identity;

namespace NomNomzBot.Infrastructure.Tests.Moderation;

/// <summary>
/// Puts a working Twitch token on file for a channel owner: the owner's account with its Twitch id, and the
/// connected Twitch connection of that same account, carrying the scopes of the sign-in grant
/// <paramref name="grant"/>. The caller saves.
/// </summary>
internal static class OwnerTwitchTokenSeed
{
    public static void Add(
        IApplicationDbContext db,
        Guid ownerUserId,
        string ownerTwitchId,
        TwitchLoginRole grant
    )
    {
        db.Users.Add(
            new()
            {
                Id = ownerUserId,
                Username = ownerUserId.ToString("N"),
                UsernameNormalized = ownerUserId.ToString("N"),
                DisplayName = ownerUserId.ToString("N"),
                TwitchUserId = ownerTwitchId,
            }
        );
        db.IntegrationConnections.Add(
            new()
            {
                Provider = AuthEnums.IntegrationProvider.Twitch,
                ProviderAccountId = ownerTwitchId,
                Status = AuthEnums.IntegrationStatus.Connected,
                Scopes = [.. TwitchLoginScopes.For(grant)],
            }
        );
    }
}
