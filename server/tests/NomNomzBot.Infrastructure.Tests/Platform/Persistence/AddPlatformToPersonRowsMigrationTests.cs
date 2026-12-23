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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// The <c>AddPlatformToPersonRows</c> migration on a real SQLite file. Rows written before it get Kick only when
/// the person is known on Kick alone; a number the Twitch person also has, or that nobody has, stays Twitch.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class AddPlatformToPersonRowsMigrationTests : IDisposable
{
    private const string PreviousMigrationId = "20261223051151_AllowSeveralChannelsPerOwner";
    private const string OnlyOnKick = "111";
    private const string OnBoth = "222";
    private const string Unknown = "333";

    private static readonly Guid Broadcaster = Guid.Parse("0192a000-0000-7000-8000-0000000000d1");
    private static readonly Guid KickOnly = Guid.Parse("0192a000-0000-7000-8000-0000000000d2");
    private static readonly Guid KickSharer = Guid.Parse("0192a000-0000-7000-8000-0000000000d3");
    private static readonly Guid TwitchSharer = Guid.Parse("0192a000-0000-7000-8000-0000000000d4");
    private static readonly DateTime Stamp = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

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

    private static async Task SeedIdentityAsync(
        AppDbContext db,
        Guid person,
        string platform,
        string number
    ) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "UserIdentities"
                ("Id", "UserId", "Provider", "ProviderUserId", "ProviderUsername", "IsPrimary", "LinkedAt",
                 "CreatedAt", "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {person}, {platform}, {number}, 'someone', 1, {Stamp}, {Stamp}, {Stamp})
            """
        );

    private static async Task SeedNumberRowsAsync(AppDbContext db, string number)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "UserTtsVoices" ("Id", "BroadcasterId", "UserId", "VoiceId", "CreatedAt", "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {Broadcaster}, {number}, 'voice', {Stamp}, {Stamp})
            """
        );
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "TtsUsageRecords"
                ("BroadcasterId", "UserId", "VoiceId", "Provider", "CharacterCount", "Failed", "WasCensored",
                 "OccurredAt", "CreatedAt", "UpdatedAt")
            VALUES ({Broadcaster}, {number}, 'voice', 'edge', 5, 0, 0, {Stamp}, {Stamp}, {Stamp})
            """
        );
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Records" ("BroadcasterId", "UserId", "RecordType", "Data", "CreatedAt", "UpdatedAt")
            VALUES ({Broadcaster}, {number}, 'song', '[]', {Stamp}, {Stamp})
            """
        );
    }

    private static async Task SeedPersonRowsAsync(AppDbContext db, Guid person, string number)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "TtsApprovalQueueEntries"
                ("Id", "BroadcasterId", "RequestedByUserId", "RequestedByTwitchUserId", "OriginalText",
                 "SpokenNames", "Provider", "Status", "VoiceId", "WasCensored", "ExpiresAt", "CreatedAt",
                 "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {Broadcaster}, {person}, {number}, 'hello', '[]', 'edge', 'pending',
                    'voice', 0, {Stamp}, {Stamp}, {Stamp})
            """
        );
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "MediaShareRequests"
                ("Id", "BroadcasterId", "RequesterUserId", "RequesterTwitchUserId", "SourceType", "SourceUrl",
                 "MediaRef", "DurationSeconds", "Status", "RequestedAt", "CreatedAt", "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {Broadcaster}, {person}, 'hash-of-the-person', 'twitch_clip', 'url', 'ref',
                    10, 'pending', {Stamp}, {Stamp}, {Stamp})
            """
        );
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "ModerationQueueItems"
                ("Id", "BroadcasterId", "TargetUserId", "TargetTwitchUserId", "Source", "Status", "CreatedAt",
                 "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {Broadcaster}, {person}, {number}, 0, 0, {Stamp}, {Stamp})
            """
        );
    }

    private async Task MigrateWithOldRowsAsync()
    {
        await using (AppDbContext old = NewContext())
        {
            await old.GetInfrastructure()
                .GetRequiredService<IMigrator>()
                .MigrateAsync(PreviousMigrationId);
            await old.Database.OpenConnectionAsync();
            await old.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");

            await SeedPersonAsync(old, KickOnly, null);
            await SeedPersonAsync(old, KickSharer, null);
            await SeedPersonAsync(old, TwitchSharer, OnBoth);
            await SeedIdentityAsync(old, KickOnly, AuthEnums.Platform.Kick, OnlyOnKick);
            await SeedIdentityAsync(old, KickSharer, AuthEnums.Platform.Kick, OnBoth);

            await SeedNumberRowsAsync(old, OnlyOnKick);
            await SeedNumberRowsAsync(old, OnBoth);
            await SeedNumberRowsAsync(old, Unknown);
            await SeedPersonRowsAsync(old, KickSharer, OnBoth);
            await SeedPersonRowsAsync(old, TwitchSharer, OnBoth);
        }

        await using AppDbContext current = NewContext();
        await current.GetInfrastructure().GetRequiredService<IMigrator>().MigrateAsync();
    }

    private async Task<Dictionary<string, string>> ReadAsync(string sql)
    {
        await using SqliteConnection connection = new(ConnectionString);
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        await using SqliteDataReader reader = await command.ExecuteReaderAsync();
        Dictionary<string, string> platforms = new(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync())
            platforms.Add(reader.GetString(0), reader.GetString(1));
        return platforms;
    }

    [Theory]
    [InlineData("UserTtsVoices", "Provider")]
    [InlineData("TtsUsageRecords", "RequesterPlatform")]
    [InlineData("Records", "Provider")]
    public async Task An_old_row_with_only_a_number_is_kick_when_only_kick_knows_the_number(
        string table,
        string column
    )
    {
        await MigrateWithOldRowsAsync();

        Dictionary<string, string> platforms = await ReadAsync(
            $"SELECT \"UserId\", \"{column}\" FROM \"{table}\""
        );

        platforms
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string>
                {
                    [OnlyOnKick] = AuthEnums.Platform.Kick,
                    [OnBoth] = AuthEnums.Platform.Twitch,
                    [Unknown] = AuthEnums.Platform.Twitch,
                }
            );
    }

    [Theory]
    [InlineData("TtsApprovalQueueEntries", "RequesterPlatform", "RequestedByUserId")]
    [InlineData("MediaShareRequests", "Provider", "RequesterUserId")]
    [InlineData("ModerationQueueItems", "Provider", "TargetUserId")]
    public async Task An_old_row_that_names_our_person_gets_that_persons_platform(
        string table,
        string column,
        string personColumn
    )
    {
        await MigrateWithOldRowsAsync();

        Dictionary<string, string> platforms = await ReadAsync(
            $"SELECT \"{personColumn}\", \"{column}\" FROM \"{table}\""
        );

        platforms[KickSharer.ToString()].Should().Be(AuthEnums.Platform.Kick);
        platforms[TwitchSharer.ToString()].Should().Be(AuthEnums.Platform.Twitch);
    }
}
