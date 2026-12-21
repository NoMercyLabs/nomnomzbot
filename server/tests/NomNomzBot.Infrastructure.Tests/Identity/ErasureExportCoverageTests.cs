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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Identity;

/// <summary>
/// Proves the data export keeps up with the schema: every table that holds a person's data is either
/// exported, named as not person data with a reason, or named as still to export. A new person-keyed
/// table in the model fails this test until someone files it in <see cref="PersonDataExportLedger"/>.
/// </summary>
public sealed class ErasureExportCoverageTests
{
    private static List<string> PersonKeyedTables()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(
                "Data Source=:memory:",
                sqliteOptions => sqliteOptions.MigrationsAssembly("NomNomzBot.Migrations.Sqlite")
            )
            .Options;
        using AppDbContext context = new(options);
        IModel model = context.GetService<IDesignTimeModel>().Model;
        return model
            .GetEntityTypes()
            .Where(entityType =>
                entityType.GetTableName() is not "Users"
                && entityType
                    .GetProperties()
                    .Any(property =>
                        PersonDataExportLedger.SubjectKeyColumns.Contains(property.Name)
                    )
            )
            .Select(entityType => entityType.GetTableName()!)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    [Fact]
    public void EveryPersonKeyedTable_IsExported_ExemptWithAReason_OrListedAsStillToExport()
    {
        List<string> tables = PersonKeyedTables();

        List<string> unfiled = tables
            .Where(table =>
                !PersonDataExportLedger.Exported.ContainsKey(table)
                && !PersonDataExportLedger.NotPersonData.ContainsKey(table)
                && !PersonDataExportLedger.StillToExport.Contains(table)
            )
            .ToList();

        int exported = tables.Count(PersonDataExportLedger.Exported.ContainsKey);
        unfiled
            .Should()
            .BeEmpty(
                $"{tables.Count} person-keyed tables exist; {exported} are exported. "
                    + "File each new one in PersonDataExportLedger."
            );
    }

    [Fact]
    public void TheLedger_NamesNoTableTheModelLacks_AndNoTableTwice()
    {
        List<string> tables = PersonKeyedTables();
        List<string> filed =
        [
            .. PersonDataExportLedger.Exported.Keys,
            .. PersonDataExportLedger.NotPersonData.Keys,
            .. PersonDataExportLedger.StillToExport,
        ];

        filed.Except(tables).Should().BeEmpty("a ledger entry must be a real person-keyed table");
        filed.GroupBy(table => table).Where(group => group.Count() > 1).Should().BeEmpty();
    }
}
