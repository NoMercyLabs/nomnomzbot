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

using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Whether a person has nothing of their own yet, so removing them loses nothing. It reads every table of
/// <see cref="PersonDataTables"/>; any row that names them makes them not empty.
/// </summary>
internal static class EmptyPerson
{
    private static readonly TimeSpan NewFor = TimeSpan.FromHours(1);

    // What the sign-in itself writes.
    private static readonly string[] SignInTables =
    [
        "AuthSessions",
        "EventJournals",
        "RefreshTokens",
        "UserIdentities",
        "Users",
    ];

    private static readonly MethodInfo HasRowMethod = typeof(EmptyPerson).GetMethod(
        nameof(HasRowAsync),
        BindingFlags.NonPublic | BindingFlags.Static
    )!;

    public static async Task<bool> IsEmptyAsync(
        IApplicationDbContext db,
        User person,
        DateTime now,
        CancellationToken cancellationToken
    )
    {
        if (db is not DbContext context || !IsNewWithoutChoice(person, now))
            return false;
        if (!await HasOneSignInAsync(db, person, cancellationToken))
            return false;

        IReadOnlyList<PersonAccount> accounts = await PersonAccount.AllOfAsync(
            db,
            person,
            cancellationToken
        );
        IReadOnlyList<IEntityType> tables = PersonDataTables.Listed(
            context.Model,
            entry => !SignInTables.Contains(entry.Table)
        );
        foreach (IEntityType table in tables)
        {
            Task<bool> hasRow =
                (Task<bool>)
                    HasRowMethod
                        .MakeGenericMethod(table.ClrType)
                        .Invoke(null, [context, person.Id, accounts, cancellationToken])!;
            if (await hasRow)
                return false;
        }
        return true;
    }

    private static bool IsNewWithoutChoice(User person, DateTime now) =>
        person.CreatedAt > now - NewFor
        && person
            is {
                ArrivalIntent: null,
                IsPlatformPrincipal: false,
                IsBot: false,
                PronounManualOverride: false,
                PrivacyOptOutEverywhere: false,
                RemovesSpamInOwnNameEverywhere: false,
            };

    private static async Task<bool> HasOneSignInAsync(
        IApplicationDbContext db,
        User person,
        CancellationToken cancellationToken
    )
    {
        List<UserIdentity> identities = await db
            .UserIdentities.IgnoreQueryFilters()
            .AsNoTracking()
            .Where(identity => identity.UserId == person.Id)
            .ToListAsync(cancellationToken);
        if (identities is not [{ DeletedAt: null } only])
            return false;

        return person.TwitchUserId is null
            || (
                only.Provider == AuthEnums.Platform.Twitch
                && only.ProviderUserId == person.TwitchUserId
            );
    }

    private static async Task<bool> HasRowAsync<TRow>(
        DbContext db,
        Guid userId,
        IReadOnlyList<PersonAccount> accounts,
        CancellationToken cancellationToken
    )
        where TRow : class =>
        await PersonRows.Of(db.Set<TRow>(), userId, accounts).AnyAsync(cancellationToken)
        || await PersonRows.Naming(db.Set<TRow>(), userId).AnyAsync(cancellationToken);
}
