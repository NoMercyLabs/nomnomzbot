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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>The schema a real install has: every SQLite migration, run one time and copied for each test.</summary>
public sealed class MigratedSqlite : IDisposable
{
    private readonly SqliteConnection _template = new("DataSource=:memory:");

    public MigratedSqlite()
    {
        _template.Open();
        using AppDbContext db = new(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(
                    _template,
                    sqlite => sqlite.MigrationsAssembly("NomNomzBot.Migrations.Sqlite")
                )
                .Options
        );
        db.Database.Migrate();
    }

    public SqliteConnection OpenCopy()
    {
        SqliteConnection copy = new("DataSource=:memory:");
        copy.Open();
        _template.BackupDatabase(copy);
        return copy;
    }

    public void Dispose() => _template.Dispose();
}
