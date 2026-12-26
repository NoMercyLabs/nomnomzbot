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
using Microsoft.EntityFrameworkCore.Query;

namespace NomNomzBot.Infrastructure.Identity;

/// <summary>
/// Erases a person's rows by the outcome in <see cref="PersonDataTables"/>: the rows go, or they stay and the named
/// columns are emptied. A row that is already empty does not count again.
/// </summary>
internal sealed class PersonTableEraser(
    DbContext db,
    Guid userId,
    IReadOnlyList<PersonAccount> accounts
)
{
    public const string ErasedId = "erased";
    public const string ErasedDisplayName = "Deleted User";
    private const string EmptyJson = "{}";

    private static readonly MethodInfo EraseMethod = Generic(nameof(EraseRowsAsync));
    private static readonly MethodInfo CountMethod = Generic(nameof(CountRowsAsync));
    private static readonly MethodInfo SetMethod = Generic(nameof(Set));

    // An erasure also empties a kept row of an earlier erasure, so the export's limit on those does not apply.
    private readonly IReadOnlyList<PersonAccount> _accounts =
    [
        .. accounts.Select(account => account with { KeptRowsAfter = account.After }),
    ];

    /// <summary>How many rows of each table <see cref="EraseAsync"/> would delete or empty.</summary>
    public Task<IReadOnlyDictionary<string, int>> CountAsync(CancellationToken cancellationToken) =>
        ForEachTableAsync(CountMethod, cancellationToken);

    /// <summary>Erases at once, past the soft delete, and returns the row count per table.</summary>
    public Task<IReadOnlyDictionary<string, int>> EraseAsync(CancellationToken cancellationToken) =>
        ForEachTableAsync(EraseMethod, cancellationToken);

    private async Task<IReadOnlyDictionary<string, int>> ForEachTableAsync(
        MethodInfo method,
        CancellationToken cancellationToken
    )
    {
        Dictionary<string, int> rows = [];
        foreach (IEntityType table in PersonDataTables.PlainlyErased(db.Model))
            rows[table.GetTableName()!] = await RunAsync(method, table, cancellationToken);
        return rows;
    }

    /// <summary>The person's rows of one table, also those a former erasure kept.</summary>
    public IQueryable<TRow> RowsOf<TRow>()
        where TRow : class => PersonRows.Of(db.Set<TRow>(), userId, _accounts);

    /// <summary>How many of these rows <see cref="ClearAsync"/> would empty.</summary>
    public Task<int> CountFilledAsync<TRow>(
        IQueryable<TRow> rows,
        CancellationToken cancellationToken
    )
        where TRow : class =>
        StillFilled(rows, ColumnsOf(db.Set<TRow>().EntityType)).CountAsync(cancellationToken);

    /// <summary>Empties the named columns of these rows and returns how many still held something.</summary>
    public Task<int> ClearAsync<TRow>(IQueryable<TRow> rows, CancellationToken cancellationToken)
        where TRow : class
    {
        IReadOnlyList<ErasedColumn> columns = ColumnsOf(db.Set<TRow>().EntityType);
        return columns.Count switch
        {
            0 => Task.FromResult(0),
            _ => StillFilled(rows, columns)
                .ExecuteUpdateAsync(
                    update =>
                    {
                        foreach (ErasedColumn column in columns)
                            SetMethod
                                .MakeGenericMethod(typeof(TRow), column.Property.ClrType)
                                .Invoke(null, [update, column]);
                    },
                    cancellationToken
                ),
        };
    }

    /// <summary>The columns that an erasure empties in a row that stays, with the value they get.</summary>
    public static IReadOnlyList<ErasedColumn> ColumnsOf(IEntityType table)
    {
        PersonTable entry = PersonDataTables.Of(table);
        IEnumerable<string> platformIds = entry.Outcome switch
        {
            ErasureOutcome.Kept => [],
            _ => entry.Keys.Where(key => table.GetProperty(key).ClrType == typeof(string)),
        };
        return
        [
            .. entry
                .ClearedColumns.Concat(platformIds)
                .Distinct()
                .Select(table.GetProperty)
                .Select(column => new ErasedColumn(column, EmptyValueOf(entry, column))),
        ];
    }

    private static object? EmptyValueOf(PersonTable entry, IProperty column) =>
        column switch
        {
            { IsNullable: true } => null,
            { Name: { } name } when name.EndsWith("Json", StringComparison.Ordinal) => EmptyJson,
            { Name: { } name } when entry.Texts.Contains(name) => "",
            { Name: { } name } when name.Contains("DisplayName", StringComparison.Ordinal) =>
                ErasedDisplayName,
            { ClrType: { } type } when type == typeof(string) => ErasedId,
            { ClrType: { IsValueType: true } type } when type == typeof(bool) => false,
            _ => throw new InvalidOperationException(
                $"{entry.Table}.{column.Name} cannot be emptied."
            ),
        };

    private Task<int> CountRowsAsync<TRow>(CancellationToken cancellationToken)
        where TRow : class =>
        PersonDataTables.Of(db.Set<TRow>().EntityType).Outcome switch
        {
            ErasureOutcome.Deleted => RowsOf<TRow>().CountAsync(cancellationToken),
            _ => CountFilledAsync(RowsOf<TRow>(), cancellationToken),
        };

    private Task<int> EraseRowsAsync<TRow>(CancellationToken cancellationToken)
        where TRow : class =>
        PersonDataTables.Of(db.Set<TRow>().EntityType).Outcome switch
        {
            ErasureOutcome.Deleted => RowsOf<TRow>().ExecuteDeleteAsync(cancellationToken),
            _ => ClearAsync(RowsOf<TRow>(), cancellationToken),
        };

    private static IQueryable<TRow> StillFilled<TRow>(
        IQueryable<TRow> rows,
        IReadOnlyList<ErasedColumn> columns
    )
        where TRow : class
    {
        ParameterExpression row = Expression.Parameter(typeof(TRow), "row");
        Expression filled = columns.Aggregate(
            (Expression)Expression.Constant(false),
            (left, column) =>
                Expression.OrElse(
                    left,
                    Expression.NotEqual(
                        PersonRows.Column(row, column.Property),
                        Expression.Constant(column.Empty, column.Property.ClrType)
                    )
                )
        );
        return rows.Where(Expression.Lambda<Func<TRow, bool>>(filled, row));
    }

    private static void Set<TRow, TValue>(UpdateSettersBuilder<TRow> update, ErasedColumn column)
    {
        ParameterExpression row = Expression.Parameter(typeof(TRow), "row");
        update.SetProperty(
            Expression.Lambda<Func<TRow, TValue>>(PersonRows.Column(row, column.Property), row),
            (TValue)column.Empty!
        );
    }

    private Task<int> RunAsync(
        MethodInfo method,
        IEntityType table,
        CancellationToken cancellationToken
    ) => (Task<int>)method.MakeGenericMethod(table.ClrType).Invoke(this, [cancellationToken])!;

    private static MethodInfo Generic(string name) =>
        typeof(PersonTableEraser).GetMethod(
            name,
            BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance
        )!;
}

/// <summary>A column that an erasure empties, and the value that stands for empty there.</summary>
internal sealed record ErasedColumn(IProperty Property, object? Empty);
