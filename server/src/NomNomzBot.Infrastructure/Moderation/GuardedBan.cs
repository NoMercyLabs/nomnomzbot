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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>
/// The only way to start a Twitch ban: the streamer and the bot are refused before Twitch is called.
/// A refusal carries a code <see cref="ProtectedAccounts.IsRefusal"/> recognizes.
/// </summary>
public static class GuardedBan
{
    /// <summary>The same guard for a ban signed by the operator in their own channel.</summary>
    public static async Task<Result<TwitchBanResult>> BanAsOperatorUnlessProtectedAsync(
        this ITwitchModerationApi moderation,
        IApplicationDbContext db,
        Guid tenantId,
        Guid operatorUserId,
        string broadcasterTwitchId,
        string targetTwitchUserId,
        string? reason,
        CancellationToken cancellationToken
    )
    {
        Result allowed = await ProtectedAccounts.EnsureNotProtectedAsync(
            db,
            tenantId,
            AuthEnums.Platform.Twitch,
            targetTwitchUserId,
            "banned",
            cancellationToken
        );
        return allowed.IsFailure switch
        {
            true => allowed.WithValue<TwitchBanResult>(null!),
            false => await moderation.BanAsOperatorAsync(
                operatorUserId,
                broadcasterTwitchId,
                targetTwitchUserId,
                reason,
                cancellationToken
            ),
        };
    }

    public static async Task<Result<TwitchBanResult>> BanUnlessProtectedAsync(
        this ITwitchModerationApi moderation,
        IApplicationDbContext db,
        Guid broadcasterId,
        string targetTwitchUserId,
        string? reason,
        CancellationToken cancellationToken
    )
    {
        Result allowed = await ProtectedAccounts.EnsureNotProtectedAsync(
            db,
            broadcasterId,
            AuthEnums.Platform.Twitch,
            targetTwitchUserId,
            "banned",
            cancellationToken
        );
        return allowed.IsFailure switch
        {
            true => allowed.WithValue<TwitchBanResult>(null!),
            false => await moderation.BanUserAsync(
                broadcasterId,
                targetTwitchUserId,
                reason,
                cancellationToken
            ),
        };
    }
}
