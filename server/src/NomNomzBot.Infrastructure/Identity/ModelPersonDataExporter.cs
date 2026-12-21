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

/// <summary>One person-keyed table of the export: its section name and the subject's rows.</summary>
internal sealed record ExportedTable(
    string Section,
    IReadOnlyList<Dictionary<string, object?>> Rows
);

/// <summary>
/// Reads the subject's rows from every person-keyed table that has no hand-written export section,
/// across every channel and soft-deleted rows included, as erasure does. Columns that name another
/// person or hold a secret are left out (see <see cref="PersonDataTables.IsExportedColumn"/>).
/// </summary>
internal static class ModelPersonDataExporter
{
    private static readonly MethodInfo ReadRowsMethod = typeof(ModelPersonDataExporter).GetMethod(
        nameof(ReadRowsAsync),
        BindingFlags.NonPublic | BindingFlags.Static
    )!;

    private static readonly MethodInfo PropertyMethod = typeof(EF).GetMethod(
        nameof(EF.Property),
        BindingFlags.Public | BindingFlags.Static
    )!;

    public static async Task<IReadOnlyList<ExportedTable>> ExportAsync(
        DbContext db,
        Guid userId,
        string? platformId,
        CancellationToken cancellationToken
    )
    {
        List<ExportedTable> tables = [];
        foreach (IEntityType entityType in PersonDataTables.PersonKeyedTables(db.Model))
        {
            string table = entityType.GetTableName()!;
            if (PersonDataTables.HandWrittenSections.ContainsKey(table))
                continue;
            Task<List<Dictionary<string, object?>>> rows =
                (Task<List<Dictionary<string, object?>>>)
                    ReadRowsMethod
                        .MakeGenericMethod(entityType.ClrType)
                        .Invoke(null, [db, entityType, userId, platformId, cancellationToken])!;
            tables.Add(new(PersonDataTables.SectionOf(table), await rows));
        }
        return tables;
    }

    private static async Task<List<Dictionary<string, object?>>> ReadRowsAsync<TEntity>(
        DbContext db,
        IEntityType entityType,
        Guid userId,
        string? platformId,
        CancellationToken cancellationToken
    )
        where TEntity : class
    {
        ParameterExpression row = Expression.Parameter(typeof(TEntity), "row");
        List<Expression> matches = entityType
            .GetProperties()
            .Where(PersonDataTables.IsSubjectKey)
            .Select(property => MatchesSubject(row, property, userId, platformId))
            .OfType<Expression>()
            .ToList();
        if (matches.Count == 0)
            return [];

        Expression<Func<TEntity, bool>> predicate = Expression.Lambda<Func<TEntity, bool>>(
            matches.Aggregate((left, right) => Expression.OrElse(left, right)),
            row
        );
        List<TEntity> entities = await db.Set<TEntity>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(predicate)
            .ToListAsync(cancellationToken);

        List<IProperty> columns = entityType
            .GetProperties()
            .Where(property =>
                property.PropertyInfo is not null
                && PersonDataTables.IsExportedColumn(property.Name)
            )
            .ToList();
        return entities
            .Select(entity =>
                columns.ToDictionary(
                    property => property.Name,
                    property => ExportValue(property.PropertyInfo!.GetValue(entity))
                )
            )
            .ToList();
    }

    // The key is a Guid (the internal user) or a string (the platform user id).
    private static Expression? MatchesSubject(
        ParameterExpression row,
        IProperty property,
        Guid userId,
        string? platformId
    )
    {
        object? subject = (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) switch
        {
            Type type when type == typeof(Guid) => userId,
            Type type when type == typeof(string) => platformId,
            _ => null,
        };
        if (subject is null)
            return null;

        Expression column = Expression.Call(
            PropertyMethod.MakeGenericMethod(property.ClrType),
            row,
            Expression.Constant(property.Name)
        );
        return Expression.Equal(column, Expression.Constant(subject, property.ClrType));
    }

    // Newtonsoft writes DateOnly and TimeOnly as objects; the export wants one ISO string.
    private static object? ExportValue(object? value) =>
        value switch
        {
            DateOnly date => date.ToString("O"),
            TimeOnly time => time.ToString("O"),
            _ => value,
        };
}
