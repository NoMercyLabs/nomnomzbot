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
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// Channels that ran before a streamer was asked who speaks keep the voice they had: nothing falls silent by the
/// upgrade. Runs the real SQLite migration chain.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class ChannelBotChoiceMigrationTests : IDisposable
{
    private const string PreviousMigrationId = "20261224060309_AddViewerProfileIsLurking";

    private static readonly Guid Running = Guid.Parse("0192d000-0000-7000-8000-0000000000a1");
    private static readonly Guid WithOwnBot = Guid.Parse("0192d000-0000-7000-8000-0000000000a2");
    private static readonly Guid NeverStarted = Guid.Parse("0192d000-0000-7000-8000-0000000000a3");

    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"nomnomz_bot_choice_{Guid.NewGuid():N}.db"
    );

    private string ConnectionString => $"Data Source={_dbPath};Default Timeout=90";

    public void Dispose()
    {
        using (SqliteConnection ownPool = new(ConnectionString))
            SqliteConnection.ClearPool(ownPool);

        foreach (string suffix in new[] { "", "-wal", "-shm", "-journal" })
            File.Delete(_dbPath + suffix);
    }

    [Theory]
    [InlineData(true, "shared")]
    [InlineData(false, "streamer")]
    public async Task A_running_channel_keeps_the_voice_it_had(bool hasSharedBot, string expected)
    {
        await using (AppDbContext old = NewContext())
        {
            await old.GetInfrastructure()
                .GetRequiredService<IMigrator>()
                .MigrateAsync(PreviousMigrationId);
            await old.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF;");
            await AddChannelAsync(old, Running, "running", isOnboarded: true);
            await AddChannelAsync(old, WithOwnBot, "withownbot", isOnboarded: true);
            await AddChannelAsync(old, NeverStarted, "neverstarted", isOnboarded: false);
            if (hasSharedBot)
                await AddBotAsync(old, Guid.NewGuid(), "shared", "900");
            Guid ownBot = Guid.NewGuid();
            await AddBotAsync(old, ownBot, "custom", "501");
            DateTime now = DateTime.UtcNow;
            await old.Database.ExecuteSqlInterpolatedAsync(
                $"""
                INSERT INTO "ChannelBotAuthorizations"
                    ("Id", "BroadcasterId", "BotAccountId", "AuthorizedAt", "IsActive", "CreatedAt", "UpdatedAt")
                VALUES ({Guid.NewGuid()}, {WithOwnBot}, {ownBot}, {now}, 1, {now}, {now})
                """
            );
        }

        await using (AppDbContext upgrade = NewContext())
            await upgrade.Database.MigrateAsync();

        await using AppDbContext read = NewContext();
        Dictionary<Guid, string?> choices = await read
            .Channels.IgnoreQueryFilters()
            .ToDictionaryAsync(channel => channel.Id, channel => channel.BotChoice);
        choices
            .Should()
            .BeEquivalentTo(
                new Dictionary<Guid, string?>
                {
                    [Running] = expected,
                    [WithOwnBot] = "own",
                    [NeverStarted] = null,
                }
            );
    }

    private AppDbContext NewContext() =>
        new(
            new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(
                    ConnectionString,
                    sqlite => sqlite.MigrationsAssembly("NomNomzBot.Migrations.Sqlite")
                )
                .Options
        );

    private static async Task AddChannelAsync(
        AppDbContext db,
        Guid id,
        string name,
        bool isOnboarded
    )
    {
        DateTime now = DateTime.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Users"
                ("Id", "DisplayName", "Username", "UsernameNormalized", "Platform", "Type",
                 "IsAnonymized", "IsBot", "IsLurking", "IsPlatformPrincipal", "PronounManualOverride",
                 "PrivacyOptOutEverywhere", "RemovesSpamInOwnNameEverywhere", "CreatedAt", "UpdatedAt")
            VALUES
                ({id}, {name}, {name}, {name}, 'twitch', 'user', 0, 0, 0, 0, 0, 0, 0, {now}, {now})
            """
        );
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Channels"
                ("Id", "OwnerUserId", "Name", "NameNormalized", "OverlayToken", "AnnounceOnConnect",
                 "BillingTierKey", "ContentLabels", "DeploymentMode", "ExternalChannelId",
                 "IsBrandedContent", "IsLive", "IsOnboarded", "Provider", "Status", "StreamDelay",
                 "Tags", "KeepActiveWhileOffline", "ViewerCasualFrom", "ViewerRegularFrom", "ViewerVeteranFrom",
                 "CreatedAt", "UpdatedAt")
            VALUES
                ({id}, {id}, {name}, {name}, {name}, 1,
                 'free', '[]', 'saas', {name},
                 0, 0, {isOnboarded}, 'twitch', 'active', 0,
                 '[]', 0, 1, 2, 3,
                 {now}, {now})
            """
        );
    }

    private static async Task AddBotAsync(
        AppDbContext db,
        Guid id,
        string identityType,
        string accountId
    )
    {
        DateTime now = DateTime.UtcNow;
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "BotAccounts"
                ("Id", "IdentityType", "Platform", "BotUserId", "BotUsername", "ConnectionId", "IsActive",
                 "CreatedAt", "UpdatedAt")
            VALUES
                ({id}, {identityType}, 'twitch', {accountId}, {accountId}, {Guid.NewGuid()}, 1, {now}, {now})
            """
        );
    }
}
