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

    private static async Task SeedSettingAsync(AppDbContext db, Guid channel, string key) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Configurations" ("BroadcasterId", "Key", "Value", "CreatedAt", "UpdatedAt")
            VALUES ({channel}, {key}, {key}, {Stamp}, {Stamp})
            """
        );

    private static async Task SeedChannelAsync(AppDbContext db, Guid id, string platform) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Channels"
                ("Id", "OwnerUserId", "Name", "NameNormalized", "OverlayToken", "AnnounceOnConnect",
                 "BillingTierKey", "ContentLabels", "DeploymentMode", "ExternalChannelId",
                 "IsBrandedContent", "IsLive", "IsOnboarded", "Provider", "Status", "StreamDelay",
                 "Tags", "KeepActiveWhileOffline", "ViewerCasualFrom", "ViewerRegularFrom", "ViewerVeteranFrom",
                 "CreatedAt", "UpdatedAt")
            VALUES
                ({id}, {id}, {platform}, {platform}, {platform}, 1,
                 'free', '[]', 'saas', {platform},
                 0, 0, 1, {platform}, 'active', 0,
                 '[]', 0, 1, 2, 3,
                 {Stamp}, {Stamp})
            """
        );

    [Fact]
    public async Task An_old_trust_key_moves_only_when_one_platform_outside_twitch_knows_the_number()
    {
        await _store.MigrateWithOldRowsAsync(
            PreviousMigrationId,
            async old =>
            {
                foreach (string number in new[] { OnlyOnKick, OnBoth, Unknown, OnlyOnTwitch })
                    await SeedSettingAsync(old, Broadcaster, $"trust:{number}");
                await SeedSettingAsync(old, Broadcaster, "trustworthy");
            }
        );

        Dictionary<string, string?> keys = await _store.ReadAsync(
            "SELECT \"Value\", \"Key\" FROM \"Configurations\""
        );

        keys.Should()
            .Contain(
                new Dictionary<string, string?>
                {
                    ["trust:111"] = "trust:kick:111",
                    ["trust:222"] = "trust:222",
                    ["trust:333"] = "trust:333",
                    ["trust:444"] = "trust:444",
                    ["trustworthy"] = "trustworthy",
                }
            );
    }

    [Fact]
    public async Task An_old_ban_key_gets_the_platform_of_its_channel_whoever_else_has_the_number()
    {
        Guid kickChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000d7");
        await _store.MigrateWithOldRowsAsync(
            PreviousMigrationId,
            async old =>
            {
                await SeedChannelAsync(old, Broadcaster, AuthEnums.Platform.Twitch);
                await SeedChannelAsync(old, kickChannel, AuthEnums.Platform.Kick);
                await SeedSettingAsync(old, Broadcaster, $"ban:{OnlyOnKick}");
                await SeedSettingAsync(old, kickChannel, $"ban:{Unknown}");
            }
        );

        Dictionary<string, string?> keys = await _store.ReadAsync(
            "SELECT \"Value\", \"Key\" FROM \"Configurations\""
        );

        keys["ban:111"].Should().Be("ban:111", "Twitch banned somebody the bot does not know");
        keys["ban:333"].Should().Be("ban:kick:333");
    }

    [Fact]
    public async Task A_key_that_names_its_platform_stays_as_it_is_and_wins_from_the_old_key()
    {
        Guid kickChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000d7");
        await _store.MigrateWithOldRowsAsync(
            PreviousMigrationId,
            async old =>
            {
                await SeedChannelAsync(old, Broadcaster, AuthEnums.Platform.Twitch);
                await SeedChannelAsync(old, kickChannel, AuthEnums.Platform.Kick);
                foreach (string prefix in new[] { "trust:", "ban:" })
                {
                    await SeedSettingAsync(old, kickChannel, $"{prefix}{OnlyOnKick}");
                    await SeedSettingAsync(old, kickChannel, $"{prefix}kick:{OnlyOnKick}");
                }
                // Another channel has only the old key, so its setting moves and is not lost.
                await SeedSettingAsync(old, Broadcaster, $"trust:{OnlyOnKick}");
            }
        );

        Dictionary<string, string?> settings = await _store.ReadAsync(
            "SELECT \"Id\" || '', \"BroadcasterId\" || ' ' || \"Key\" || ' was ' || \"Value\" FROM \"Configurations\" WHERE \"Key\" LIKE 'trust:%' OR \"Key\" LIKE 'ban:%'"
        );

        settings
            .Values.Select(setting => setting?.ToLowerInvariant())
            .Should()
            .BeEquivalentTo(
                $"{kickChannel} trust:kick:111 was trust:kick:111",
                $"{kickChannel} ban:kick:111 was ban:kick:111",
                $"{Broadcaster} trust:kick:111 was trust:111"
            );
    }

    private static async Task SeedRedemptionAsync(AppDbContext db, Guid channel, string id) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Redemptions"
                ("BroadcasterId", "RedemptionId", "RewardId", "RewardTitle", "UserId", "UserDisplayName",
                 "Cost", "Status", "RedeemedAt", "UpdatedAt")
            VALUES ({channel}, {id}, 'reward', 'Hydrate', {OnBoth}, 'someone', 100, 'fulfilled', {Stamp}, {Stamp})
            """
        );

    [Fact]
    public async Task An_old_redemption_is_a_kick_persons_only_in_a_kick_channel()
    {
        Guid kickChannel = Guid.Parse("0192a000-0000-7000-8000-0000000000d7");
        await _store.MigrateWithOldRowsAsync(
            PreviousMigrationId,
            async old =>
            {
                await SeedChannelAsync(old, Broadcaster, AuthEnums.Platform.Twitch);
                await SeedChannelAsync(old, kickChannel, AuthEnums.Platform.Kick);
                await SeedRedemptionAsync(old, Broadcaster, "on-twitch");
                await SeedRedemptionAsync(old, kickChannel, "on-kick");
            }
        );

        Dictionary<string, string?> platforms = await _store.ReadAsync(
            "SELECT \"RedemptionId\", \"Provider\" FROM \"Redemptions\""
        );

        platforms
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    ["on-twitch"] = AuthEnums.Platform.Twitch,
                    ["on-kick"] = AuthEnums.Platform.Kick,
                }
            );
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
