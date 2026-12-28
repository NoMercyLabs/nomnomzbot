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
using NomNomzBot.Infrastructure.Platform.Persistence;
using Npgsql;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// The schema a real install has: every migration, run one time and copied for each test. It is SQLite, or
/// Postgres when <c>NNZ_TEST_PG_CONNECTION</c> names a server, so the same tests prove both.
/// </summary>
public sealed class MigratedStore : IDisposable
{
    private static readonly string? Server = Environment.GetEnvironmentVariable(
        "NNZ_TEST_PG_CONNECTION"
    );

    private readonly string _folder = Directory.CreateTempSubdirectory("nnz-migrated-").FullName;
    private readonly string _template;

    public MigratedStore()
        : this(beforeMigration: null) { }

    /// <summary>The schema right before the named migration, or the whole schema for null.</summary>
    internal MigratedStore(string? beforeMigration)
    {
        _template = ConnectionTo("template");
        using AppDbContext db = NewDb(_template);
        db.Database.Migrate(beforeMigration is null ? null : MigrationBefore(db, beforeMigration));
    }

    public static bool IsPostgres => Server is not null;

    /// <summary>The id of the migration before this one. Takes a name, because each database has its own ids.</summary>
    internal static string MigrationBefore(AppDbContext db, string name)
    {
        List<string> ids = [.. db.Database.GetMigrations()];
        return ids[ids.FindIndex(id => id.EndsWith($"_{name}", StringComparison.Ordinal)) - 1];
    }

    /// <summary>Makes a fresh database and returns its connection string.</summary>
    public string NewCopy()
    {
        string copy = ConnectionTo("copy");
        if (IsPostgres)
        {
            OnServer($"CREATE DATABASE {NameOf(copy)} TEMPLATE {NameOf(_template)}");
            return copy;
        }
        using SqliteConnection from = new(_template);
        using SqliteConnection to = new(copy);
        from.Open();
        to.Open();
        from.BackupDatabase(to);
        return copy;
    }

    public static void Drop(string copy)
    {
        if (IsPostgres)
            OnServer($"DROP DATABASE IF EXISTS {NameOf(copy)} WITH (FORCE)");
        else
            File.Delete(new SqliteConnectionStringBuilder(copy).DataSource);
    }

    /// <summary>A context on its own connection, set up as the bot sets it up.</summary>
    public static AppDbContext NewDb(string connection, params IInterceptor[] interceptors) =>
        new(OptionsFor<AppDbContext>(connection, interceptors));

    /// <summary>The options of <see cref="NewDb"/>, for a test that makes its own context.</summary>
    public static DbContextOptions<TContext> OptionsFor<TContext>(
        string connection,
        params IInterceptor[] interceptors
    )
        where TContext : DbContext
    {
        DbContextOptionsBuilder<TContext> options = new();
        if (IsPostgres)
            options.UseNpgsql(
                connection,
                npgsql =>
                    npgsql
                        .ConfigureDataSource(source => source.EnableDynamicJson())
                        .EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null)
            );
        else
            options.UseSqlite(
                connection,
                sqlite => sqlite.MigrationsAssembly("NomNomzBot.Migrations.Sqlite")
            );
        return options.AddInterceptors(interceptors).Options;
    }

    /// <summary>Turns the foreign keys of one connection on or off, so a test can write rows in any order.</summary>
    public static string ForeignKeys(bool on) =>
        (IsPostgres, on) switch
        {
            (true, true) => "SET session_replication_role = origin",
            (true, false) => "SET session_replication_role = replica",
            (false, true) => "PRAGMA foreign_keys = ON",
            (false, false) => "PRAGMA foreign_keys = OFF",
        };

    /// <summary>Makes every delete in a table fail until <see cref="AllowDeletes"/>.</summary>
    public static string BlockDeletes(string table) =>
        IsPostgres switch
        {
            true => "CREATE FUNCTION block_delete() RETURNS trigger LANGUAGE plpgsql AS "
                + "$$ BEGIN RAISE EXCEPTION 'blocked'; END $$; "
                + $"CREATE TRIGGER block_delete BEFORE DELETE ON \"{table}\" "
                + "FOR EACH ROW EXECUTE FUNCTION block_delete()",
            false => $"CREATE TRIGGER block_delete BEFORE DELETE ON \"{table}\" "
                + "BEGIN SELECT RAISE(ABORT, 'blocked'); END",
        };

    public static string AllowDeletes(string table) =>
        IsPostgres switch
        {
            true => $"DROP TRIGGER block_delete ON \"{table}\"",
            false => "DROP TRIGGER block_delete",
        };

    public void Dispose()
    {
        Drop(_template);
        Directory.Delete(_folder, recursive: true);
    }

    private string ConnectionTo(string kind)
    {
        string name = $"nnz_{kind}_{Guid.NewGuid():N}";
        return IsPostgres switch
        {
            true => new NpgsqlConnectionStringBuilder(Server)
            {
                Database = name,
                Pooling = false,
            }.ConnectionString,
            false => $"DataSource={Path.Combine(_folder, name)};Pooling=False",
        };
    }

    private static string NameOf(string connection) =>
        new NpgsqlConnectionStringBuilder(connection).Database!;

    private static void OnServer(string statement)
    {
        using NpgsqlConnection server = new(Server);
        server.Open();
        using NpgsqlCommand command = new(statement, server);
        command.ExecuteNonQuery();
    }
}
