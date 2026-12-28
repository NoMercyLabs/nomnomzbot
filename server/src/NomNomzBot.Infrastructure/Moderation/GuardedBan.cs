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
/// The only way to start a Twitch ban, or a restriction in another channel: the streamer and the bot are refused
/// before Twitch is called. A refusal carries a code <see cref="ProtectedAccounts.IsRefusal"/> recognizes.
/// </summary>
public static class GuardedBan
{
    // Twitch suspicious-user status: the account's messages are hidden from chat until a moderator acts.
    private const string Restricted = "RESTRICTED";

    /// <summary>
    /// Twitch refuses a second ban of the same account: the account is banned all the same, but by somebody else.
    /// The sentence can be in the message or in the detail.
    /// </summary>
    internal static bool IsAlreadyBanned(Result ban) =>
        SaysAlreadyBanned(ban.ErrorMessage) || SaysAlreadyBanned(ban.ErrorDetail);

    private static bool SaysAlreadyBanned(string? error) =>
        error is not null && error.Contains("already banned", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Twitch refuses a restriction the account already has, with the same sentence as for a moderator of the
    /// channel. So this only says something about an account the bot restricted there before.
    /// </summary>
    internal static bool IsAlreadyRestricted(Result restriction) =>
        restriction.ErrorDetail?.Contains(
            "status update is not allowed",
            StringComparison.OrdinalIgnoreCase
        )
            is true;

    /// <summary>
    /// The same guard for a restriction the operator signs in a channel they moderate. The channel may be unknown
    /// to the bot: its Twitch id alone then names the streamer.
    /// </summary>
    public static async Task<
        Result<TwitchSuspiciousUserStatus>
    > RestrictAsOperatorUnlessProtectedAsync(
        this ITwitchModerationApi moderation,
        IApplicationDbContext db,
        Guid operatorUserId,
        string broadcasterTwitchId,
        string targetTwitchUserId,
        CancellationToken cancellationToken
    )
    {
        Result allowed = await ProtectedAccounts.EnsureNotProtectedInTwitchChannelAsync(
            db,
            broadcasterTwitchId,
            targetTwitchUserId,
            "restricted",
            cancellationToken
        );
        return allowed.IsFailure switch
        {
            true => allowed.WithValue<TwitchSuspiciousUserStatus>(null!),
            false => await moderation.AddSuspiciousStatusAsOperatorAsync(
                operatorUserId,
                broadcasterTwitchId,
                targetTwitchUserId,
                Restricted,
                cancellationToken
            ),
        };
    }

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
