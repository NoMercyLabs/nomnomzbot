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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Domain.Identity.Entities;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The accounts of a person who erases their data. An account goes, unless a ban or a strike is still held against
/// it: then a mark stays, with the id and no name, which tells who comes back. Run it after
/// <see cref="PersonModerationRows"/>, which removes what is held against nobody any more.
/// </summary>
internal sealed class PersonAccountRows(
    IApplicationDbContext db,
    User user,
    IReadOnlyList<PersonAccount> accounts,
    PersonTableEraser eraser
)
{
    /// <summary>An unlinked account still has its name, so it is no mark and its next holder gets nothing.</summary>
    public static readonly Expression<Func<UserIdentity, bool>> IsMark = identity =>
        identity.DeletedAt != null
        && identity.ProviderUsername == PersonTableEraser.ErasedId
        && identity.ProviderDisplayName == null
        && identity.ProviderAvatarUrl == null;

    private static readonly Func<UserIdentity, bool> IsMarkRow = IsMark.Compile();

    /// <summary>Whether a sign-in with this account reaches its user, or takes over what is held against them.</summary>
    public static bool LeadsBack(UserIdentity identity) =>
        identity.DeletedAt is null || IsMarkRow(identity);

    /// <summary>How many accounts <see cref="EraseAsync"/> would remove or strip of their name.</summary>
    public async Task<int> CountAsync(CancellationToken cancellationToken) =>
        Named(await RowsAsync(cancellationToken));

    public async Task<int> EraseAsync(DateTime now, CancellationToken cancellationToken)
    {
        List<UserIdentity> rows = await RowsAsync(cancellationToken);
        List<Guid> kept = [];
        foreach ((string provider, string id) in AccountsOf(rows))
        {
            if (!await new KeptRulings(db, [user.Id], provider, id).AnyAsync(cancellationToken))
                continue;

            List<UserIdentity> held =
            [
                .. rows.Where(row => row.Provider == provider && row.ProviderUserId == id),
            ];
            UserIdentity? stays =
                held.FirstOrDefault(row => row.DeletedAt is null) ?? held.FirstOrDefault(IsMarkRow);
            if (stays is null)
                db.UserIdentities.Add(NewMark(provider, id, now));
            else
                kept.Add(stays.Id);
        }

        IQueryable<UserIdentity> own = eraser.RowsOf<UserIdentity>();
        await own.Where(row => !kept.Contains(row.Id)).ExecuteDeleteAsync(cancellationToken);
        await eraser.ClearAsync(own, cancellationToken);
        await own.Where(row => row.DeletedAt == null)
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(row => row.DeletedAt, now)
                        .SetProperty(row => row.IsPrimary, false)
                        .SetProperty(row => row.ConnectionId, (Guid?)null)
                        .SetProperty(row => row.LastLoginAt, (DateTime?)null),
                cancellationToken
            );
        return Named(rows);
    }

    private Task<List<UserIdentity>> RowsAsync(CancellationToken cancellationToken) =>
        eraser.RowsOf<UserIdentity>().AsNoTracking().ToListAsync(cancellationToken);

    // A mark of an earlier erasure has nothing left to erase.
    private static int Named(List<UserIdentity> rows) => rows.Count(row => !IsMarkRow(row));

    /// <summary>The accounts the person has now, or had until an earlier erasure; not the ones they unlinked.</summary>
    private IEnumerable<(string Provider, string Id)> AccountsOf(List<UserIdentity> rows) =>
        accounts
            .Where(account => account.Until is null)
            .Select(account => (account.Provider, account.Id))
            .Concat(rows.Where(IsMarkRow).Select(row => (row.Provider, row.ProviderUserId)))
            .Distinct();

    private UserIdentity NewMark(string provider, string id, DateTime now) =>
        new()
        {
            UserId = user.Id,
            Provider = provider,
            ProviderUserId = id,
            ProviderUsername = PersonTableEraser.ErasedId,
            LinkedAt = user.CreatedAt,
            DeletedAt = now,
        };
}
