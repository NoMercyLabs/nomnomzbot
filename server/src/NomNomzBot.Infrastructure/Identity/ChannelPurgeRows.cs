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

/// <summary>The rows of one channel in the tables of <see cref="ChannelPurgeTables"/>, and their delete.</summary>
internal sealed class ChannelPurgeRows(
    DbContext db,
    IReadOnlyList<ChannelPurgeStep> steps,
    Guid channelId,
    string? twitchId
)
{
    private const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;

    /// <summary>
    /// Deletes the channel's rows of one table. It refuses when a row that is not the channel's still points
    /// to them, because the database would delete that row too.
    /// </summary>
    public async Task<int> DeleteAsync(ChannelPurgeStep step, CancellationToken ct)
    {
        foreach (IForeignKey key in step.Entity.GetReferencingForeignKeys())
        {
            if (key.DeleteBehavior == DeleteBehavior.SetNull)
                continue;
            if (key.DeclaringEntityType == step.Entity)
                await CallAsync<int>(
                    nameof(ClearColumnAsync),
                    [step.Entity.ClrType],
                    step,
                    key.Properties.Single().Name,
                    ct
                );
            else if (await HasStrayAsync(step, key, ct))
                throw new InvalidOperationException(
                    $"A row of {key.DeclaringEntityType.GetTableName()} that is not this channel's points "
                        + $"to its {step.Table.Table}."
                );
        }
        return await CallAsync<int>(nameof(DeleteRowsAsync), [step.Entity.ClrType], step, ct);
    }

    private Task<bool> HasStrayAsync(ChannelPurgeStep step, IForeignKey key, CancellationToken ct)
    {
        IProperty column = key.Properties.Single();
        return CallAsync<bool>(
            nameof(PointsHereAsync),
            [
                key.DeclaringEntityType.ClrType,
                step.Entity.ClrType,
                key.PrincipalKey.Properties.Single().ClrType,
            ],
            step,
            column,
            key.PrincipalKey.Properties.Single().Name,
            ct
        );
    }

    private Task<T> CallAsync<T>(string method, Type[] types, params object[] arguments) =>
        (Task<T>)
            typeof(ChannelPurgeRows)
                .GetMethod(method, Hidden)!
                .MakeGenericMethod(types)
                .Invoke(this, arguments)!;

    private Task<int> DeleteRowsAsync<TRow>(ChannelPurgeStep step, CancellationToken ct)
        where TRow : class => Of<TRow>(step).ExecuteDeleteAsync(ct);

    // SQLite refuses a parent row while a child of the same table still names it, also in one statement.
    private Task<int> ClearColumnAsync<TRow>(
        ChannelPurgeStep step,
        string column,
        CancellationToken ct
    )
        where TRow : class =>
        Of<TRow>(step)
            .ExecuteUpdateAsync(
                row => row.SetProperty(item => EF.Property<Guid?>(item, column), (Guid?)null),
                ct
            );

    private Task<bool> PointsHereAsync<TRow, TTarget, TKey>(
        ChannelPurgeStep step,
        IProperty column,
        string targetKey,
        CancellationToken ct
    )
        where TRow : class
        where TTarget : class
    {
        ParameterExpression row = Expression.Parameter(typeof(TRow), "row");
        IQueryable<TKey> targets = Of<TTarget>(step)
            .Select(target => EF.Property<TKey>(target, targetKey));
        return db.Set<TRow>()
            .IgnoreQueryFilters()
            .AnyAsync(
                Expression.Lambda<Func<TRow, bool>>(IsIn(Column(row, column), targets), row),
                ct
            );
    }

    /// <summary>The channel's rows of one table, soft-deleted ones included.</summary>
    private IQueryable<TRow> Of<TRow>(ChannelPurgeStep step)
        where TRow : class
    {
        ParameterExpression row = Expression.Parameter(typeof(TRow), "row");
        List<Expression> matches =
        [
            .. step.Table.Columns.Select(column => NamesChannel(row, step.Entity, column)),
            .. step.Table.Parents.Select(parent =>
                IsIn(Column(row, step.Entity.GetProperty(parent.Column)), ParentIds(parent.Table))
            ),
        ];
        if (step.Table.TwitchIdColumn is { } twitchColumn && twitchId is not null)
            matches.Add(
                Expression.Equal(
                    Column(row, step.Entity.GetProperty(twitchColumn)),
                    Expression.Constant(twitchId)
                )
            );
        Expression body = matches.Aggregate(
            (Expression)Expression.Constant(false),
            Expression.OrElse
        );
        return db.Set<TRow>()
            .IgnoreQueryFilters()
            .Where(Expression.Lambda<Func<TRow, bool>>(body, row));
    }

    private BinaryExpression NamesChannel(
        ParameterExpression row,
        IEntityType entity,
        string columnName
    )
    {
        IProperty column = entity.GetProperty(columnName);
        object value = (column.ClrType == typeof(string)) switch
        {
            true => channelId.ToString(),
            false => channelId,
        };
        return Expression.Equal(Column(row, column), Expression.Constant(value, column.ClrType));
    }

    private IQueryable<Guid> ParentIds(string table)
    {
        ChannelPurgeStep parent = steps.Single(step => step.Table.Table == table);
        return (IQueryable<Guid>)
            typeof(ChannelPurgeRows)
                .GetMethod(nameof(IdsOf), Hidden)!
                .MakeGenericMethod(parent.Entity.ClrType)
                .Invoke(this, [parent])!;
    }

    private IQueryable<Guid> IdsOf<TRow>(ChannelPurgeStep step)
        where TRow : class => Of<TRow>(step).Select(row => EF.Property<Guid>(row, "Id"));

    private static MethodCallExpression IsIn<TKey>(Expression column, IQueryable<TKey> ids) =>
        Expression.Call(
            typeof(Queryable),
            nameof(Queryable.Contains),
            [typeof(TKey)],
            ids.Expression,
            (column.Type == typeof(TKey)) switch
            {
                true => column,
                false => Expression.Convert(column, typeof(TKey)),
            }
        );

    private static MethodCallExpression Column(Expression row, IProperty column) =>
        Expression.Call(
            typeof(EF),
            nameof(EF.Property),
            [column.ClrType],
            row,
            Expression.Constant(column.Name)
        );
}
