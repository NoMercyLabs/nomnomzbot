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
using NomNomzBot.Domain.Analytics.Entities;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Infrastructure.Platform.Persistence;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// Lurking moves from the person to the person's profile in one channel. The upgrade keeps every person and
/// profile, carries no old value over, and leaves a schema the previous version can still write to while both
/// versions run. Runs the real SQLite migration chain, so a missing or wrong migration fails here.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class ViewerProfileIsLurkingMigrationTests : IDisposable
{
    private const string PreviousMigrationId = "20261223144422_AddPrivacyOptOutMarkers";

    private static readonly DateTime Now = new(2026, 12, 24, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Guid ViewerId = Guid.Parse("0192b200-0000-7000-8000-0000000000b1");
    private static readonly Guid OwnerId = Guid.Parse("0192b200-0000-7000-8000-0000000000b2");
    private static readonly Guid ChannelId = Guid.Parse("0192b200-0000-7000-8000-0000000000b3");

    private readonly string _dbPath = Path.Combine(
        Path.GetTempPath(),
        $"nomnomz_viewer_lurking_{Guid.NewGuid():N}.db"
    );

    private string ConnectionString => $"Data Source={_dbPath};Default Timeout=90";

    public void Dispose()
    {
        using (SqliteConnection ownPool = new(ConnectionString))
            SqliteConnection.ClearPool(ownPool);

        foreach (
            string path in new[]
            {
                _dbPath,
                $"{_dbPath}-wal",
                $"{_dbPath}-shm",
                $"{_dbPath}-journal",
            }
        )
        {
            if (File.Exists(path))
                File.Delete(path);
        }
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

    // The previous version's writes: it names the person's column and does not know the profile's.
    private static async Task WriteAsThePreviousVersionAsync(
        AppDbContext db,
        Guid userId,
        string login
    )
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Users"
                ("Id", "DisplayName", "Username", "UsernameNormalized", "Platform", "Type",
                 "IsAnonymized", "IsBot", "IsLurking", "IsPlatformPrincipal", "PrivacyOptOutEverywhere",
                 "PronounManualOverride", "RemovesSpamInOwnNameEverywhere", "CreatedAt", "UpdatedAt")
            VALUES
                ({userId}, {login}, {login}, {login}, 'twitch', 'user',
                 0, 0, 1, 0, 0, 0, 0, {Now}, {Now})
            """
        );
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "ViewerProfiles"
                ("Id", "BroadcasterId", "ViewerUserId", "ViewerTwitchUserId", "TotalWatchSeconds",
                 "TotalMessages", "TotalCommandsUsed", "TotalRedemptions", "TotalSongRequests",
                 "IsFollower", "IsSubscriber", "IsAnalyticsOptedOut", "AnalyticsOptOutFromPrivacy",
                 "CreatedAt", "UpdatedAt")
            VALUES
                ({Guid.CreateVersion7()}, {ChannelId}, {userId}, {login}, 0,
                 7, 0, 0, 0,
                 0, 0, 0, 0, {Now}, {Now})
            """
        );
    }

    private static async Task SeedChannelAsync(AppDbContext db)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Users"
                ("Id", "DisplayName", "Username", "UsernameNormalized", "Platform", "Type",
                 "IsAnonymized", "IsBot", "IsLurking", "IsPlatformPrincipal", "PrivacyOptOutEverywhere",
                 "PronounManualOverride", "RemovesSpamInOwnNameEverywhere", "CreatedAt", "UpdatedAt")
            VALUES
                ({OwnerId}, 'Streamer', 'streamer', 'streamer', 'twitch', 'user',
                 0, 0, 0, 0, 0, 0, 0, {Now}, {Now})
            """
        );
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Channels"
                ("Id", "OwnerUserId", "Name", "NameNormalized", "OverlayToken", "AnnounceOnConnect",
                 "BillingTierKey", "ContentLabels", "DeploymentMode", "ExternalChannelId",
                 "IsBrandedContent", "IsLive", "IsOnboarded", "Provider", "Status", "StreamDelay",
                 "Tags", "CreatedAt", "UpdatedAt")
            VALUES
                ({ChannelId}, {OwnerId}, 'streamer', 'streamer', 'legacy-tok', 1,
                 'free', '[]', 'self_host_full', 'ext-old',
                 0, 0, 1, 'twitch', 'active', 0,
                 '[]', {Now}, {Now})
            """
        );
    }

    [Fact]
    public async Task An_upgrade_keeps_the_viewer_and_carries_no_old_lurk_value_into_a_channel()
    {
        await using (AppDbContext seedContext = NewContext())
        {
            IMigrator migrator = seedContext.GetInfrastructure().GetRequiredService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigrationId);
            await SeedChannelAsync(seedContext);
            await WriteAsThePreviousVersionAsync(seedContext, ViewerId, "lurker");
        }

        await using (AppDbContext migrateContext = NewContext())
            await migrateContext.Database.MigrateAsync();

        await using AppDbContext assertContext = NewContext();
        User viewer = await assertContext.Users.SingleAsync(user => user.Id == ViewerId);
        viewer.Username.Should().Be("lurker");
        ViewerProfile profile = await assertContext.ViewerProfiles.SingleAsync();
        profile.ViewerUserId.Should().Be(ViewerId);
        profile.TotalMessages.Should().Be(7);
        profile.IsLurking.Should().BeFalse("the old value had no channel");
    }

    [Fact]
    public async Task After_the_upgrade_the_previous_version_can_still_write_and_so_can_this_one()
    {
        await using (AppDbContext migrateContext = NewContext())
        {
            await migrateContext.Database.MigrateAsync();
            await SeedChannelAsync(migrateContext);
            await WriteAsThePreviousVersionAsync(migrateContext, ViewerId, "lurker");
        }

        await using (AppDbContext writeContext = NewContext())
        {
            writeContext.Users.Add(
                new()
                {
                    Username = "newcomer",
                    UsernameNormalized = "newcomer",
                    DisplayName = "Newcomer",
                }
            );
            await writeContext.SaveChangesAsync();
        }

        await using AppDbContext assertContext = NewContext();
        ViewerProfile profile = await assertContext.ViewerProfiles.SingleAsync();
        profile.ViewerUserId.Should().Be(ViewerId);
        profile.IsLurking.Should().BeFalse();
        bool oldColumn = await assertContext
            .Database.SqlQuery<bool>(
                $"""SELECT "IsLurking" AS "Value" FROM "Users" WHERE "Username" = 'newcomer'"""
            )
            .SingleAsync();
        oldColumn.Should().BeFalse("the previous version reads this column and must find a value");
    }
}
