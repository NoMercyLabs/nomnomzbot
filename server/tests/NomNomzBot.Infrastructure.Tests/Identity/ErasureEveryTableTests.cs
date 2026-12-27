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

using System.Data.Common;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Identity;
using NomNomzBot.Infrastructure.Platform.Persistence;
using static NomNomzBot.Infrastructure.Tests.Identity.PersonTableRows;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Erases a person who has a row in EVERY table with a person as its key, on a database that checks its foreign keys.
/// </summary>
public sealed class ErasureEveryTableTests : IDisposable
{
    private readonly PersonTableFixture _people = new(checksForeignKeys: true);

    public void Dispose() => _people.Dispose();

    [Fact]
    public async Task Erasure_reaches_every_table_the_list_calls_erased_and_leaves_nothing_of_the_person_there()
    {
        await using AppDbContext db = _people.NewDbContext();
        List<IEntityType> tables = PersonTableFixture.KeyedTables(db, _ => true);
        await _people.SeedAsync(tables);

        Result<ErasureRequestDto> erased = await PersonTableFixture
            .Service(db)
            .RequestErasureAsync(new(SubjectUser, null, "self_service", "deployment"));

        erased.IsSuccess.Should().BeTrue(erased.ErrorMessage);
        ComplianceAuditLog audit = await db.ComplianceAuditLogs.SingleAsync();
        audit
            .TablesAffected.Should()
            .BeEquivalentTo(
                tables
                    .Where(table =>
                        PersonDataTables.Of(table)
                            is { Outcome: ErasureOutcome.Deleted }
                                or { ErasedBy: nameof(ErasureService) }
                        || PersonTableEraser.ColumnsOf(table).Count > 0
                    )
                    .Select(table => table.GetTableName()!)
                    .Concat(["Users", "CryptoKeys"]),
                "the erasure and the list name the same tables"
            );
        NamesOf(tables, table => IsDeleted(table) && _people.CountOf(table, SubjectUser) > 0)
            .Should()
            .BeEmpty("the list says these rows go");
        NamesOf(tables, table => IsProtection(table) && _people.CountOf(table, SubjectUser) == 0)
            .Should()
            .BeEmpty("a ban must not go away with an erasure");
        ColumnsThatHoldTheSubject(tables).Should().BeEmpty();
        NamesOf(tables, table => _people.CountOf(table, OtherUser) == 0)
            .Should()
            .BeEmpty("the other person keeps every row");
    }

    [Fact]
    public async Task The_account_row_of_an_erased_person_must_stay_because_kept_rows_point_at_it()
    {
        await using AppDbContext db = _people.NewDbContext();
        await _people.SeedAsync(PersonTableFixture.KeyedTables(db, _ => true));
        await PersonTableFixture
            .Service(db)
            .RequestErasureAsync(new(SubjectUser, null, "self_service", "deployment"));

        Func<Task> deleteAccount = () =>
            db.Users.Where(user => user.Id == SubjectUser).ExecuteDeleteAsync();

        await deleteAccount.Should().ThrowAsync<DbException>();
    }

    private static bool IsDeleted(IEntityType table) =>
        PersonDataTables.Of(table).Outcome == ErasureOutcome.Deleted;

    private static bool IsProtection(IEntityType table) =>
        PersonDataTables.Of(table) is { Outcome: ErasureOutcome.Kept, KeptBecause: not null };

    private static List<string> NamesOf(List<IEntityType> tables, Func<IEntityType, bool> wanted) =>
        [.. tables.Where(wanted).Select(table => table.GetTableName()!)];

    private List<string> ColumnsThatHoldTheSubject(List<IEntityType> tables) =>
        [
            .. from table in tables
            let entry = PersonDataTables.Of(table)
            from column in entry.Names.Concat(entry.Texts).Concat(entry.Keys)
            where
                !entry.LeftByErasure.Contains(column)
                && !(entry.Outcome == ErasureOutcome.Kept && entry.Keys.Contains(column))
                && table.GetProperty(column).ClrType == typeof(string)
                && _people.CountRows(entry.Table, column, SubjectMarker) > 0
            select $"{entry.Table}.{column}",
        ];
}
