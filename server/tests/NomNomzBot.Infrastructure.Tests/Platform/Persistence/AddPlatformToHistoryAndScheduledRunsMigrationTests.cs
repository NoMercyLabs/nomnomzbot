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
/// The <c>AddPlatformToHistoryAndScheduledRuns</c> migration on a real SQLite file. An old row gets a platform only
/// when exactly one platform knows its number; else it keeps none, and no other part of it changes.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class AddPlatformToHistoryAndScheduledRunsMigrationTests : IDisposable
{
    private const string PreviousMigrationId = "20261224142330_AddChannelBotChoice";

    private readonly PersonPlatformMigrationStore _store = new();

    public void Dispose() => _store.Dispose();

    private static async Task SeedJsonRowAsync(AppDbContext db, string recordType, string json) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Records" ("BroadcasterId", "UserId", "RecordType", "Data", "CreatedAt", "UpdatedAt")
            VALUES ({Broadcaster}, 'moderator', {recordType}, {json}, {Stamp}, {Stamp})
            """
        );

    private static async Task SeedHistoryAsync(AppDbContext db, Guid person, string number) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "ModerationHistoryEntries"
                ("Id", "BroadcasterId", "SubjectUserId", "SubjectTwitchUserId", "ActionType", "OccurredAt",
                 "CreatedAt", "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {Broadcaster}, {person}, {number}, 'ban', {Stamp}, {Stamp}, {Stamp})
            """
        );

    private static async Task SeedScheduledRunAsync(AppDbContext db, string number) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "ScheduledPipelineTasks"
                ("Id", "BroadcasterId", "PipelineId", "TargetKind", "Status", "TriggeredByUserId",
                 "TriggeredByDisplayName", "VariablesJson", "DueAt", "CreatedAt")
            VALUES ({Guid.NewGuid()}, {Broadcaster}, {Guid.NewGuid()}, 0, 'pending', {number}, 'someone', '[]',
                    1, 1)
            """
        );

    private Task MigrateWithOldRowsAsync() =>
        _store.MigrateWithOldRowsAsync(
            PreviousMigrationId,
            async old =>
            {
                foreach (string number in new[] { OnlyOnKick, OnBoth, Unknown, OnlyOnTwitch })
                {
                    await SeedScheduledRunAsync(old, number);
                    await SeedJsonRowAsync(
                        old,
                        "moderation_action",
                        $$"""{"Action":"ban","TargetUserId":"{{number}}","TargetUsername":"some\u0022one","Reason":null,"DurationSeconds":60}"""
                    );
                    await SeedJsonRowAsync(
                        old,
                        "user_note",
                        $$"""{"SubjectTwitchUserId":"{{number}}","Content":"It's \u0022fine\u0022","Pinned":true}"""
                    );
                }

                await SeedHistoryAsync(old, KickOnly, OnlyOnKick);
                await SeedHistoryAsync(old, KickSharer, OnBoth);
                await SeedHistoryAsync(old, TwitchSharer, OnBoth);
                await SeedHistoryAsync(old, TwitchOnly, Unknown);
            }
        );

    [Theory]
    [InlineData(
        "SELECT \"TriggeredByUserId\", \"TriggeredByPlatform\" FROM \"ScheduledPipelineTasks\""
    )]
    [InlineData(
        "SELECT json_extract(\"Data\", '$.TargetUserId'), json_extract(\"Data\", '$.Provider') FROM \"Records\" WHERE \"RecordType\" = 'moderation_action'"
    )]
    [InlineData(
        "SELECT json_extract(\"Data\", '$.SubjectTwitchUserId'), json_extract(\"Data\", '$.SubjectPlatform') FROM \"Records\" WHERE \"RecordType\" = 'user_note'"
    )]
    public async Task An_old_row_gets_a_platform_only_when_one_platform_knows_the_number(string sql)
    {
        await MigrateWithOldRowsAsync();

        Dictionary<string, string?> platforms = await _store.ReadAsync(sql);

        platforms
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    [OnlyOnKick] = AuthEnums.Platform.Kick,
                    [OnBoth] = null,
                    [Unknown] = null,
                    [OnlyOnTwitch] = AuthEnums.Platform.Twitch,
                }
            );
    }

    [Fact]
    public async Task An_old_history_entry_gets_the_platform_where_its_own_person_has_the_number()
    {
        await MigrateWithOldRowsAsync();

        Dictionary<string, string?> platforms = await _store.ReadAsync(
            "SELECT \"SubjectUserId\", \"Provider\" FROM \"ModerationHistoryEntries\""
        );

        platforms[KickOnly.ToString()].Should().Be(AuthEnums.Platform.Kick);
        platforms[KickSharer.ToString()].Should().Be(AuthEnums.Platform.Kick);
        platforms[TwitchSharer.ToString()].Should().Be(AuthEnums.Platform.Twitch);
        platforms[TwitchOnly.ToString()].Should().BeNull("that person never had this number");
    }

    [Fact]
    public async Task The_words_of_an_old_note_and_the_facts_of_an_old_action_stay_as_they_were()
    {
        await MigrateWithOldRowsAsync();

        Dictionary<string, string?> notes = await _store.ReadAsync(
            "SELECT json_extract(\"Data\", '$.SubjectTwitchUserId'), json_extract(\"Data\", '$.Content') || json_type(\"Data\", '$.Pinned') FROM \"Records\" WHERE \"RecordType\" = 'user_note'"
        );
        Dictionary<string, string?> actions = await _store.ReadAsync(
            "SELECT json_extract(\"Data\", '$.TargetUserId'), json_extract(\"Data\", '$.TargetUsername') || json_type(\"Data\", '$.Reason') || json_extract(\"Data\", '$.DurationSeconds') FROM \"Records\" WHERE \"RecordType\" = 'moderation_action'"
        );

        notes.Values.Should().HaveCount(4).And.AllBe("It's \"fine\"true");
        actions.Values.Should().HaveCount(4).And.AllBe("some\"onenull60");
    }
}
