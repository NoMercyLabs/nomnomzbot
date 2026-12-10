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

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Migrations.Sqlite;

/// <summary>
/// Design-time factory that targets SQLite, so <c>dotnet ef migrations add … -p NomNomzBot.Migrations.Sqlite</c>
/// scaffolds the SQLite migration set into THIS assembly (the second provider set, deployment-distribution §8 /
/// deployment-profile "two migration sets"). The Postgres set stays in NomNomzBot.Infrastructure. At runtime the
/// lite profile binds <c>UseSqlite(...).MigrationsAssembly("NomNomzBot.Migrations.Sqlite")</c> so EF discovers
/// exactly this set; the two sets never collide because they live in separate assemblies.
/// </summary>
public sealed class SqliteDesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // Honour NOMNOMZ_DATA_DIR the same way the running app does (SelfHostDataPaths). Without this, a
        // tool that points the factory at a throwaway database silently migrates ./nomnomz.db instead —
        // which made scripts/migration-check.ps1 report on a database it had never touched.
        string? dataDir = Environment.GetEnvironmentVariable("NOMNOMZ_DATA_DIR");
        string databaseFile = string.IsNullOrWhiteSpace(dataDir) switch
        {
            true => "./nomnomz.db",
            false => Path.Combine(dataDir, "nomnomz.db"),
        };

        DbContextOptionsBuilder<AppDbContext> optionsBuilder = new();
        optionsBuilder.UseSqlite(
            $"Data Source={databaseFile}",
            sqliteOptions => sqliteOptions.MigrationsAssembly("NomNomzBot.Migrations.Sqlite")
        );
        return new(optionsBuilder.Options);
    }
}
