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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// The database of one test that makes its own context: SQLite in memory, where <c>EnsureCreated</c> makes the tables,
/// or a copy of the migrated Postgres (see <see cref="MigratedStore"/>), which has them. Without the foreign keys, a
/// test can write a row and leave out the rows it points at.
/// </summary>
internal sealed class OneTestDatabase : IDisposable
{
    private static readonly Lazy<MigratedStore> Migrated = new(() => new());

    private readonly SqliteConnection? _sqlite;
    private readonly string _postgres = "";

    public OneTestDatabase(bool checksForeignKeys)
    {
        if (MigratedStore.IsPostgres)
        {
            string role = checksForeignKeys ? "origin" : "replica";
            _postgres = new NpgsqlConnectionStringBuilder(Migrated.Value.NewCopy())
            {
                Options = $"-c session_replication_role={role}",
            }.ConnectionString;
            return;
        }
        _sqlite = new(
            new SqliteConnectionStringBuilder
            {
                DataSource = ":memory:",
                ForeignKeys = checksForeignKeys,
            }.ConnectionString
        );
        _sqlite.Open();
    }

    public DbContextOptions<TContext> OptionsFor<TContext>(params IInterceptor[] interceptors)
        where TContext : DbContext =>
        _sqlite switch
        {
            null => MigratedStore.OptionsFor<TContext>(_postgres, interceptors),
            _ => new DbContextOptionsBuilder<TContext>()
                .UseSqlite(_sqlite)
                .AddInterceptors(interceptors)
                .Options,
        };

    public void Dispose()
    {
        if (_sqlite is null)
            MigratedStore.Drop(_postgres);
        else
            _sqlite.Dispose();
    }
}
