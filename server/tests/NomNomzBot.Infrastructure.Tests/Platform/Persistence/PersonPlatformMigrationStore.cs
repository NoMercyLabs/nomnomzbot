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
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// A real SQLite file that stops before a migration, takes rows of the old version, and then migrates. It knows a
/// Kick-only person, and a Kick and a Twitch person who share one number.
/// </summary>
internal sealed class PersonPlatformMigrationStore : IDisposable
{
    public const string OnlyOnKick = "111";
    public const string OnBoth = "222";
    public const string Unknown = "333";
    public const string OnlyOnTwitch = "444";

    private const string PeopleMigrationId = "20261223051151_AllowSeveralChannelsPerOwner";

    public static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");
    public static readonly Guid KickOnly = Guid.Parse("0192a000-0000-7000-8000-0000000000d2");
    public static readonly Guid KickSharer = Guid.Parse("0192a000-0000-7000-8000-0000000000d3");
    public static readonly Guid TwitchSharer = Guid.Parse("0192a000-0000-7000-8000-0000000000d4");
    public static readonly Guid TwitchOnly = Guid.Parse("0192a000-0000-7000-8000-0000000000d5");
    public static readonly DateTime Stamp = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"nomnomz_person_platform_{Guid.NewGuid():N}.db"
    );

    private string ConnectionString => $"Data Source={_dbPath};Default Timeout=90";

    public void Dispose()
    {
        using (SqliteConnection ownPool = new(ConnectionString))
            SqliteConnection.ClearPool(ownPool);

        foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" })
            File.Delete(_dbPath + suffix);
    }

    public async Task MigrateWithOldRowsAsync(
        string previousMigrationId,
        Func<AppDbContext, Task> seedOldRowsAsync
    )
    {
        await using (AppDbContext older = NewContext())
        {
            // People go in before the later required user columns exist, so each migration adds its own default.
            await older
                .GetInfrastructure()
                .GetRequiredService<IMigrator>()
                .MigrateAsync(PeopleMigrationId);
            await SeedPersonAsync(older, KickOnly, twitchId: null);
            await SeedPersonAsync(older, KickSharer, twitchId: null);
            await SeedPersonAsync(older, TwitchSharer, OnBoth);
            await SeedPersonAsync(older, TwitchOnly, OnlyOnTwitch);
            await SeedKickIdentityAsync(older, KickOnly, OnlyOnKick);
            await SeedKickIdentityAsync(older, KickSharer, OnBoth);
        }

        await using (AppDbContext old = NewContext())
        {
            await old.GetInfrastructure()
                .GetRequiredService<IMigrator>()
                .MigrateAsync(previousMigrationId);
            await old.Database.OpenConnectionAsync();
            await old.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");

            await seedOldRowsAsync(old);
        }

        await using AppDbContext current = NewContext();
        await current.GetInfrastructure().GetRequiredService<IMigrator>().MigrateAsync();
    }

    /// <summary>The first column of every row, with the second; null where the row holds none.</summary>
    public async Task<Dictionary<string, string?>> ReadAsync(string sql)
    {
        await using SqliteConnection connection = new(ConnectionString);
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        await using SqliteDataReader reader = await command.ExecuteReaderAsync();
        Dictionary<string, string?> values = new(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync())
            values.Add(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetString(1));
        return values;
    }

    private AppDbContext NewContext()
    {
        DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(
                ConnectionString,
                sqliteOptions => sqliteOptions.MigrationsAssembly("NomNomzBot.Migrations.Sqlite")
            )
            .Options;
        return new(options);
    }

    private static async Task SeedPersonAsync(AppDbContext db, Guid id, string? twitchId)
    {
        string platform = twitchId is null ? AuthEnums.Platform.Kick : AuthEnums.Platform.Twitch;
        string name = id.ToString();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Users"
                ("Id", "TwitchUserId", "Username", "UsernameNormalized", "DisplayName", "Platform", "Type",
                 "IsAnonymized", "IsBot", "IsLurking", "IsPlatformPrincipal", "PronounManualOverride",
                 "RemovesSpamInOwnNameEverywhere", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {twitchId}, {name}, {name}, {name}, {platform}, 'user', 0, 0, 0, 0, 0, 0, {Stamp}, {Stamp})
            """
        );
    }

    private static async Task SeedKickIdentityAsync(AppDbContext db, Guid person, string number) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "UserIdentities"
                ("Id", "UserId", "Provider", "ProviderUserId", "ProviderUsername", "IsPrimary", "LinkedAt",
                 "CreatedAt", "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {person}, {AuthEnums.Platform.Kick}, {number}, 'someone', 1, {Stamp},
                    {Stamp}, {Stamp})
            """
        );
}
