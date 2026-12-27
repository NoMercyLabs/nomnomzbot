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
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The rows of one table that belong to a person: by their user row, or by the id of one of their accounts on the
/// row's own platform, as the entry in <see cref="PersonDataTables"/> says. Export and erasure both read through
/// this, so they always cover the same rows.
/// </summary>
internal static class PersonRows
{
    private static readonly MethodInfo PropertyMethod = typeof(EF).GetMethod(
        nameof(EF.Property),
        BindingFlags.Public | BindingFlags.Static
    )!;

    /// <summary>Every channel's rows of the person, soft-deleted ones included.</summary>
    public static IQueryable<TRow> Of<TRow>(
        DbSet<TRow> table,
        Guid userId,
        IReadOnlyList<PersonAccount> accounts
    )
        where TRow : class
    {
        IEntityType entityType = table.EntityType;
        PersonTable entry = PersonDataTables.Of(entityType);
        ParameterExpression row = Expression.Parameter(typeof(TRow), "row");
        return Matching(
            table,
            row,
            entry.Keys.SelectMany(key =>
                MatchesOf(row, entityType, entry, entityType.GetProperty(key), userId, accounts)
            )
        );
    }

    /// <summary>
    /// Every channel's rows with the internal user id in any listed column, so also the rows of others that the
    /// person made or decided. Soft-deleted ones included.
    /// </summary>
    public static IQueryable<TRow> Naming<TRow>(DbSet<TRow> table, Guid userId)
        where TRow : class
    {
        IEntityType entityType = table.EntityType;
        PersonTable entry = PersonDataTables.Of(entityType);
        HashSet<string> listed = [.. entry.Keys, .. entry.Names, .. entry.Withheld];
        ParameterExpression row = Expression.Parameter(typeof(TRow), "row");
        List<IProperty> columns =
        [
            .. entityType.GetProperties().Where(column => listed.Contains(column.Name)),
        ];
        return Matching(
            table,
            row,
            [
                .. columns
                    .Where(column =>
                        column.ClrType == typeof(Guid) || column.ClrType == typeof(Guid?)
                    )
                    .Select(column => EqualTo(row, column, userId)),
                .. columns
                    .Where(column =>
                        column.ClrType == typeof(string)
                        && column.Name.EndsWith("Id", StringComparison.Ordinal)
                    )
                    .Select(column => EqualTo(row, column, userId.ToString())),
            ]
        );
    }

    private static IQueryable<TRow> Matching<TRow>(
        DbSet<TRow> table,
        ParameterExpression row,
        IEnumerable<Expression> matches
    )
        where TRow : class
    {
        Expression body = matches.Aggregate(
            (Expression)Expression.Constant(false),
            (left, right) => Expression.OrElse(left, right)
        );
        return table.IgnoreQueryFilters().Where(Expression.Lambda<Func<TRow, bool>>(body, row));
    }

    // The key is a Guid (the internal user) or a string (the id on the row's platform).
    private static IEnumerable<Expression> MatchesOf(
        ParameterExpression row,
        IEntityType entityType,
        PersonTable entry,
        IProperty key,
        Guid userId,
        IReadOnlyList<PersonAccount> accounts
    )
    {
        if (key.ClrType != typeof(string))
            return [EqualTo(row, key, userId)];

        Expression? platform = PlatformOf(row, entityType, entry);
        IProperty? writtenAt = entry.WrittenAt switch
        {
            { } column => entityType.GetProperty(column),
            null => null,
        };
        // Without a time, a row cannot be proven to date from when this person held the account.
        return accounts
            .Where(account => platform is not null || account.Provider == entry.OnlyPlatform)
            .Select(account =>
                entry.Outcome switch
                {
                    ErasureOutcome.Kept => account with { After = account.KeptRowsAfter },
                    _ => account,
                }
            )
            .Where(account => writtenAt is not null || account is { After: null, Until: null })
            .Select(account => MatchesAccount(row, key, platform, writtenAt, account));
    }

    private static MethodCallExpression? PlatformOf(
        ParameterExpression row,
        IEntityType entityType,
        PersonTable entry
    )
    {
        if (entry.Platform is not { } platform)
            return null;
        if (entry.PlatformParent is not { } parentName)
            return Column(row, entityType.GetProperty(platform));

        INavigation parent = entityType.GetNavigations().Single(link => link.Name == parentName);
        return Column(
            Read(row, parent.ClrType, parentName),
            parent.TargetEntityType.GetProperty(platform)
        );
    }

    private static Expression MatchesAccount(
        ParameterExpression row,
        IProperty key,
        Expression? platform,
        IProperty? writtenAt,
        PersonAccount account
    )
    {
        Expression match = EqualTo(row, key, account.Id);
        if (platform is not null)
            match = Expression.AndAlso(
                match,
                Expression.Equal(platform, Expression.Constant(account.Provider))
            );
        if (writtenAt is null)
            return match;

        if (account.After is { } after)
            match = Expression.AndAlso(
                match,
                Expression.GreaterThan(
                    Column(row, writtenAt),
                    Expression.Constant(after, writtenAt.ClrType)
                )
            );
        if (account.Until is { } until)
            match = Expression.AndAlso(
                match,
                Expression.LessThanOrEqual(
                    Column(row, writtenAt),
                    Expression.Constant(until, writtenAt.ClrType)
                )
            );
        return match;
    }

    private static BinaryExpression EqualTo(
        ParameterExpression row,
        IProperty column,
        object value
    ) => Expression.Equal(Column(row, column), Expression.Constant(value, column.ClrType));

    /// <summary>The value of a mapped column inside a query over the row's entity.</summary>
    public static MethodCallExpression Column(Expression row, IProperty column) =>
        Read(row, column.ClrType, column.Name);

    private static MethodCallExpression Read(Expression row, Type type, string name) =>
        Expression.Call(PropertyMethod.MakeGenericMethod(type), row, Expression.Constant(name));
}
