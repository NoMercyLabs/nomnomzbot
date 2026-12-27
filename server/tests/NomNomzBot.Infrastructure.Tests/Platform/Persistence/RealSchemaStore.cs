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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Infrastructure.Platform.Persistence;
using NomNomzBot.Infrastructure.Tests.Platform.Deployment;
using Npgsql;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// The production <see cref="AppDbContext"/> on its own throwaway database, foreign keys on. Use
/// <see cref="Providers"/> as member data to run one test on every store the bot ships on.
/// </summary>
internal sealed class RealSchemaStore : IAsyncDisposable
{
    private const string Sqlite = "sqlite";
    private const string Postgres = "postgres";

    private RealSchemaStore(AppDbContext db) => Db = db;

    public AppDbContext Db { get; }

    /// <summary>SQLite always, Postgres where <see cref="PostgresFactAttribute"/> tests run too.</summary>
    public static TheoryData<string> Providers()
    {
        TheoryData<string> providers = [Sqlite];
        if (PostgresFactAttribute.IsReachable(PostgresRunOnceGuardTests.ConnectionString))
            providers.Add(Postgres);
        return providers;
    }

    /// <summary>With a <paramref name="tenant"/> the tenant filter hides rows as it does in a request.</summary>
    public static async Task<RealSchemaStore> OpenAsync(
        string provider,
        ICurrentTenantService? tenant = null
    )
    {
        DbContextOptionsBuilder<AppDbContext> options = new();
        if (provider == Postgres)
            options.UseNpgsql(
                NewPostgresDatabase(),
                npgsql => npgsql.ConfigureDataSource(source => source.EnableDynamicJson())
            );
        else
            options.UseSqlite("DataSource=:memory:");

        AppDbContext db = tenant switch
        {
            null => new(options.Options),
            _ => new(options.Options, tenant),
        };
        // An in-memory SQLite database lives exactly as long as its open connection.
        if (provider == Sqlite)
            await db.Database.OpenConnectionAsync();
        await db.Database.EnsureCreatedAsync();
        return new(db);
    }

    public async ValueTask DisposeAsync()
    {
        await Db.Database.EnsureDeletedAsync();
        await Db.DisposeAsync();
    }

    private static string NewPostgresDatabase() =>
        new NpgsqlConnectionStringBuilder(PostgresRunOnceGuardTests.ConnectionString)
        {
            Database = $"nnz_test_{Guid.NewGuid():N}",
            Pooling = false,
        }.ConnectionString;
}
