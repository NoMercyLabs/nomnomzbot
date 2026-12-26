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
using NomNomzBot.Domain.Identity.Enums;
using NomNomzBot.Infrastructure.Platform.Persistence;
using static NomNomzBot.Infrastructure.Tests.Platform.Persistence.PersonPlatformMigrationStore;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// The <c>AddPlatformToPersonRows</c> migration on a real SQLite file. Rows written before it get Kick only when
/// the person is known on Kick alone; a number the Twitch person also has, or that nobody has, stays Twitch.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class AddPlatformToPersonRowsMigrationTests : IDisposable
{
    private const string PreviousMigrationId = "20261223051151_AllowSeveralChannelsPerOwner";

    private readonly PersonPlatformMigrationStore _store = new();

    public void Dispose() => _store.Dispose();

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

    private Task MigrateWithOldRowsAsync() =>
        _store.MigrateWithOldRowsAsync(
            PreviousMigrationId,
            async old =>
            {
                await SeedNumberRowsAsync(old, OnlyOnKick);
                await SeedNumberRowsAsync(old, OnBoth);
                await SeedNumberRowsAsync(old, Unknown);
                await SeedPersonRowsAsync(old, KickSharer, OnBoth);
                await SeedPersonRowsAsync(old, TwitchSharer, OnBoth);
            }
        );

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

        Dictionary<string, string?> platforms = await _store.ReadAsync(
            $"SELECT \"UserId\", \"{column}\" FROM \"{table}\""
        );

        platforms
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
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

        Dictionary<string, string?> platforms = await _store.ReadAsync(
            $"SELECT \"{personColumn}\", \"{column}\" FROM \"{table}\""
        );

        platforms[KickSharer.ToString()].Should().Be(AuthEnums.Platform.Kick);
        platforms[TwitchSharer.ToString()].Should().Be(AuthEnums.Platform.Twitch);
    }
}
