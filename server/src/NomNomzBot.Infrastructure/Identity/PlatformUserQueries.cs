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
/// Finds the person behind an id a platform sent. Two platforms can hand out the same number, so the id
/// only names a person together with its platform.
/// </summary>
public static class PlatformUserQueries
{
    public static IQueryable<User> UsersOnPlatform(
        this IApplicationDbContext db,
        string provider,
        string externalId
    )
    {
        if (provider == AuthEnums.Platform.Twitch)
            return db.Users.Where(user => user.TwitchUserId == externalId);

        return db.Users.Where(user =>
            db.UserIdentities.Any(identity =>
                identity.UserId == user.Id
                && identity.Provider == provider
                && identity.ProviderUserId == externalId
            )
        );
    }

    /// <summary>
    /// True when an id meant as a Twitch id is known, but only as an account on another platform. An id
    /// nobody holds is not refused: the bot does not know everybody on Twitch.
    /// </summary>
    public static async Task<bool> IsOnAnotherPlatformOnlyAsync(
        this IApplicationDbContext db,
        string twitchUserId,
        CancellationToken ct = default
    )
    {
        if (await db.UsersOnPlatform(AuthEnums.Platform.Twitch, twitchUserId).AnyAsync(ct))
            return false;

        return await db.UserIdentities.AnyAsync(
            identity =>
                identity.ProviderUserId == twitchUserId
                && identity.Provider != AuthEnums.Platform.Twitch,
            ct
        );
    }

    /// <summary>The account that stands for a person: Twitch first, then the account they first came with.</summary>
    public static async Task<(string Platform, string Id)?> MainAccountOfAsync(
        this IApplicationDbContext db,
        Guid personId,
        CancellationToken ct = default
    )
    {
        ILookup<Guid, (string Platform, string Id)> accounts = await db.AccountsOfAsync(
            db.Users.Where(user => user.Id == personId).Select(user => user.Id),
            ct
        );
        return accounts.Contains(personId) ? accounts[personId].First() : null;
    }

    /// <summary>
    /// Every account of many people, the main one first (see <see cref="MainAccountOfAsync"/>). A person
    /// without an account is absent.
    /// </summary>
    public static async Task<ILookup<Guid, (string Platform, string Id)>> AccountsOfAsync(
        this IApplicationDbContext db,
        IQueryable<Guid> people,
        CancellationToken ct = default
    )
    {
        var onTwitch = await db
            .Users.Where(user => people.Contains(user.Id) && user.TwitchUserId != null)
            .Select(user => new { user.Id, user.TwitchUserId })
            .ToListAsync(ct);
        List<UserIdentity> identities = await db
            .UserIdentities.AsNoTracking()
            .Where(identity => people.Contains(identity.UserId))
            .OrderByDescending(identity => identity.IsPrimary)
            .ThenBy(identity => identity.LinkedAt)
            .ToListAsync(ct);

        return onTwitch
            .Select(user =>
                (Person: user.Id, Platform: AuthEnums.Platform.Twitch, Id: user.TwitchUserId!)
            )
            .Concat(
                identities.Select(row =>
                    (Person: row.UserId, Platform: row.Provider, Id: row.ProviderUserId)
                )
            )
            .Distinct()
            .ToLookup(row => row.Person, row => (row.Platform, row.Id));
    }

    /// <summary>The display names of many people in one read. A person without a user row is absent.</summary>
    public static async Task<Dictionary<Guid, string>> DisplayNamesAsync(
        this IApplicationDbContext db,
        IEnumerable<Guid?> userIds,
        CancellationToken ct = default
    )
    {
        List<Guid> ids = [.. userIds.OfType<Guid>().Distinct()];
        if (ids.Count == 0)
            return [];

        return await db
            .Users.Where(user => ids.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, ct);
    }

    /// <summary>The holders of many accounts on several platforms, keyed by platform and id.</summary>
    public static async Task<Dictionary<(string Platform, string Id), User>> HoldersOfAccountsAsync(
        this IApplicationDbContext db,
        IQueryable<User> people,
        IEnumerable<(string Platform, string Id)> accounts,
        CancellationToken ct = default
    )
    {
        Dictionary<(string Platform, string Id), User> holders = [];
        foreach (
            IGrouping<string, (string Platform, string Id)> onPlatform in accounts
                .Distinct()
                .GroupBy(account => account.Platform)
        )
        {
            Dictionary<string, User> found = await db.HoldersOnPlatformAsync(
                people,
                onPlatform.Key,
                [.. onPlatform.Select(account => account.Id)],
                ct
            );
            foreach ((string id, User holder) in found)
                holders[(onPlatform.Key, id)] = holder;
        }

        return holders;
    }

    /// <summary>
    /// The holders of many ids on one platform, keyed by that id. An id nobody holds is absent.
    /// <paramref name="people"/> is the user query to read from, so a caller can include what it shows.
    /// </summary>
    public static async Task<Dictionary<string, User>> HoldersOnPlatformAsync(
        this IApplicationDbContext db,
        IQueryable<User> people,
        string provider,
        IReadOnlyList<string> externalIds,
        CancellationToken ct = default
    )
    {
        Dictionary<string, User> holders = new(StringComparer.Ordinal);
        if (provider == AuthEnums.Platform.Twitch)
        {
            List<User> onTwitch = await people
                .Where(user => user.TwitchUserId != null && externalIds.Contains(user.TwitchUserId))
                .ToListAsync(ct);
            foreach (User user in onTwitch)
                holders[user.TwitchUserId!] = user;
            return holders;
        }

        List<UserIdentity> accounts = await db
            .UserIdentities.Where(identity =>
                identity.Provider == provider && externalIds.Contains(identity.ProviderUserId)
            )
            .ToListAsync(ct);
        List<Guid> holderIds = [.. accounts.Select(account => account.UserId)];
        Dictionary<Guid, User> found = await people
            .Where(user => holderIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, ct);
        foreach (UserIdentity account in accounts)
            if (found.TryGetValue(account.UserId, out User? holder))
                holders[account.ProviderUserId] = holder;
        return holders;
    }
}
