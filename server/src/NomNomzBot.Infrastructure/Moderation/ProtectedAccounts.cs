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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Moderation;

/// <summary>Whose account a ban or timeout would hit.</summary>
public enum ProtectedAccount
{
    None,
    Streamer,
    Bot,
}

/// <summary>
/// Tells whether a platform user id is the streamer or the bot, so a ban or timeout can refuse it. An id counts
/// only on its own platform: Twitch and Kick both use plain numbers, so the pair (provider, id) is what matches.
/// The streamer is every channel the owner has and every account linked to the owner.
/// </summary>
public static class ProtectedAccounts
{
    public const string BroadcasterRefusalCode = "CANNOT_MODERATE_BROADCASTER";
    public const string BotRefusalCode = "CANNOT_MODERATE_BOT";

    public static bool IsRefusal(string? errorCode) =>
        errorCode is BroadcasterRefusalCode or BotRefusalCode;

    /// <summary>Success for a normal account; a failure that says why for the streamer or the bot.</summary>
    /// <param name="done">What would have happened to the account: "banned" or "timed out".</param>
    public static async Task<Result> EnsureNotProtectedAsync(
        IApplicationDbContext db,
        Guid tenantId,
        string provider,
        string userId,
        string done,
        CancellationToken cancellationToken
    ) =>
        await ClassifyAsync(db, tenantId, provider, userId, cancellationToken) switch
        {
            ProtectedAccount.Streamer => StreamerRefusal(done),
            ProtectedAccount.Bot => Result.Failure(
                $"The bot can't be {done}. It is protected from moderation.",
                BotRefusalCode
            ),
            _ => Result.Success(),
        };

    /// <summary>
    /// The same check for a channel known by its Twitch id, also when the bot does not serve it: its own id is
    /// always the streamer's.
    /// </summary>
    public static async Task<Result> EnsureNotProtectedInTwitchChannelAsync(
        IApplicationDbContext db,
        string broadcasterTwitchId,
        string userId,
        string done,
        CancellationToken cancellationToken
    )
    {
        if (broadcasterTwitchId == userId)
            return StreamerRefusal(done);

        Guid tenantId = await db
            .Channels.Where(channel => channel.TwitchChannelId == broadcasterTwitchId)
            .Select(channel => channel.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return await EnsureNotProtectedAsync(
            db,
            tenantId,
            AuthEnums.Platform.Twitch,
            userId,
            done,
            cancellationToken
        );
    }

    private static Result StreamerRefusal(string done) =>
        Result.Failure(
            $"The broadcaster can't be {done}. The channel owner's own accounts are protected from moderation.",
            BroadcasterRefusalCode
        );

    public static async Task<ProtectedAccount> ClassifyAsync(
        IApplicationDbContext db,
        Guid tenantId,
        string provider,
        string userId,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrEmpty(userId))
            return ProtectedAccount.None;

        Guid? ownerId = await db
            .Channels.Where(c => c.Id == tenantId)
            .Select(c => (Guid?)c.OwnerUserId)
            .FirstOrDefaultAsync(cancellationToken);

        if (
            ownerId is { } owner
            && await IsStreamerAsync(db, owner, provider, userId, cancellationToken)
        )
            return ProtectedAccount.Streamer;

        bool isBot = await db
            .BotAccounts.IgnoreQueryFilters()
            .AnyAsync(
                b =>
                    b.Platform == provider
                    && b.BotUserId == userId
                    && b.IsActive
                    && b.DeletedAt == null,
                cancellationToken
            );
        return isBot switch
        {
            true => ProtectedAccount.Bot,
            false => ProtectedAccount.None,
        };
    }

    private static async Task<bool> IsStreamerAsync(
        IApplicationDbContext db,
        Guid owner,
        string provider,
        string userId,
        CancellationToken cancellationToken
    )
    {
        bool ownsChannel = await db.Channels.AnyAsync(
            c =>
                c.OwnerUserId == owner
                && c.Provider == provider
                && (c.TwitchChannelId == userId || c.ExternalChannelId == userId),
            cancellationToken
        );
        return ownsChannel
            || await db.UserIdentities.AnyAsync(
                i => i.UserId == owner && i.Provider == provider && i.ProviderUserId == userId,
                cancellationToken
            );
    }
}
