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
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Who keeps their platform ids after an erasure: an owner, or they could never reach their channel again, and a
/// person with an opt-out, because the opt-out finds them by those ids. The ids go when that reason goes.
/// </summary>
internal static class KeptPlatformIds
{
    public static async Task<bool> AreNeededAsync(
        DbContext db,
        User user,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        DateTime expiredBefore = ChannelDeletionPolicy.DeletedBefore(now);
        return user.PrivacyOptOutEverywhere
            || await db.Set<Channel>()
                .IgnoreQueryFilters()
                .AnyAsync(
                    channel =>
                        channel.OwnerUserId == user.Id
                        && (channel.DeletedAt == null || channel.DeletedAt > expiredBefore),
                    cancellationToken
                )
            || await db.Set<Domain.Economy.Entities.LeaderboardOptOut>()
                .IgnoreQueryFilters()
                .AnyAsync(
                    row => row.ViewerUserId == user.Id && row.DeletedAt == null,
                    cancellationToken
                );
    }

    /// <summary>The erased people who can need their ids for this channel. Ask before its rows are deleted.</summary>
    public static Task<List<Guid>> WaitingForAsync(
        AppDbContext db,
        Guid channelId,
        CancellationToken cancellationToken
    ) =>
        db
            .Users.IgnoreQueryFilters()
            .Where(user =>
                user.IsAnonymized
                && (
                    db.Channels.IgnoreQueryFilters()
                        .Any(channel => channel.Id == channelId && channel.OwnerUserId == user.Id)
                    || db.LeaderboardOptOuts.IgnoreQueryFilters()
                        .Any(row => row.BroadcasterId == channelId && row.ViewerUserId == user.Id)
                )
            )
            .Select(user => user.Id)
            .ToListAsync(cancellationToken);

    /// <summary>Removes the ids of these people, unless they still need them or came back after the erasure.</summary>
    public static async Task ReleaseAsync(
        AppDbContext db,
        IReadOnlyList<Guid> userIds,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        List<User> people = await db
            .Users.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(user => userIds.Contains(user.Id))
            .ToListAsync(cancellationToken);
        foreach (User user in people)
        {
            if (
                ErasureService.HoldsProfile(user)
                || await AreNeededAsync(db, user, now, cancellationToken)
            )
                continue;

            IReadOnlyList<PersonAccount> accounts = await PersonAccount.AllOfAsync(
                db,
                user,
                cancellationToken
            );
            PersonAccountRows rows = new(
                db,
                user,
                accounts,
                new(db, user.Id, accounts),
                keepsIds: false
            );
            if (!await rows.HasNamedAccountAsync(cancellationToken))
                await rows.EraseAsync(now, cancellationToken);
        }
    }
}
