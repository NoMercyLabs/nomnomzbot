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
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// The rows of one table that belong to a person: by their user row, or by the id of one of their accounts on the
/// row's own platform. Export and erasure both read through this, so they always cover the same rows.
/// </summary>
internal static class PersonRows
{
    private const string CreatedAtColumn = "CreatedAt";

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
        ParameterExpression row = Expression.Parameter(typeof(TRow), "row");
        List<Expression> matches =
        [
            .. entityType
                .GetProperties()
                .Where(PersonDataTables.IsSubjectKey)
                .SelectMany(key => MatchesOf(row, entityType, key, userId, accounts)),
        ];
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
        IProperty key,
        Guid userId,
        IReadOnlyList<PersonAccount> accounts
    )
    {
        Type type = Nullable.GetUnderlyingType(key.ClrType) ?? key.ClrType;
        if (type == typeof(Guid))
            return [EqualTo(row, key, userId)];
        if (type != typeof(string))
            return [];

        IProperty? platform = PersonDataTables.PlatformColumnOf(entityType);
        IProperty? createdAt = entityType.FindProperty(CreatedAtColumn);
        // A table without a platform column only ever holds Twitch ids. Without a creation time, a row cannot be
        // proven to date from before an unlink, so the unlinked account does not claim it.
        return accounts
            .Where(account => platform is not null || account.Provider == AuthEnums.Platform.Twitch)
            .Where(account => createdAt is not null || account.Until is null)
            .Select(account => MatchesAccount(row, key, platform, createdAt, account));
    }

    private static Expression MatchesAccount(
        ParameterExpression row,
        IProperty key,
        IProperty? platform,
        IProperty? createdAt,
        PersonAccount account
    )
    {
        Expression match = EqualTo(row, key, account.Id);
        if (platform is not null)
            match = Expression.AndAlso(match, EqualTo(row, platform, account.Provider));
        if (account.Until is { } until && createdAt is not null)
            match = Expression.AndAlso(
                match,
                Expression.LessThanOrEqual(
                    Column(row, createdAt),
                    Expression.Constant(until, createdAt.ClrType)
                )
            );
        return match;
    }

    private static BinaryExpression EqualTo(
        ParameterExpression row,
        IProperty column,
        object value
    ) => Expression.Equal(Column(row, column), Expression.Constant(value, column.ClrType));

    private static MethodCallExpression Column(ParameterExpression row, IProperty column) =>
        Expression.Call(
            PropertyMethod.MakeGenericMethod(column.ClrType),
            row,
            Expression.Constant(column.Name)
        );
}
