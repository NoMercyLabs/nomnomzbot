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

using Microsoft.EntityFrameworkCore.Migrations;
using NomNomzBot.Application.Community;

namespace NomNomzBot.Infrastructure.Platform.Persistence;

/// <summary>
/// Names the platform of the person on rows written before the <c>AddPlatformToPersonRows</c> migration, for both
/// migration sets. A row leaves the column default (Twitch) only when the platform is certain.
/// </summary>
public static class PersonPlatformBackfill
{
    public static void Run(MigrationBuilder migrationBuilder)
    {
        FromNumber(migrationBuilder, "UserTtsVoices", "Provider", "UserId");
        FromNumber(migrationBuilder, "TtsUsageRecords", "RequesterPlatform", "UserId");
        FromNumber(migrationBuilder, "Records", "Provider", "UserId");

        FromPerson(
            migrationBuilder,
            "TtsApprovalQueueEntries",
            "RequesterPlatform",
            "RequestedByUserId",
            "RequestedByTwitchUserId"
        );
        // This table's number column holds a hash of our person's id, so only the person itself can tell.
        SetOnlyPlatform(
            migrationBuilder,
            "MediaShareRequests",
            "Provider",
            """i."UserId" = "MediaShareRequests"."RequesterUserId" """,
            """u."Id" = "MediaShareRequests"."RequesterUserId" AND u."TwitchUserId" IS NOT NULL"""
        );
        FromPerson(
            migrationBuilder,
            "ModerationQueueItems",
            "Provider",
            "TargetUserId",
            "TargetTwitchUserId"
        );
    }

    /// <summary>
    /// The rows of the <c>AddPlatformToHistoryAndScheduledRuns</c> migration. Their platform starts as null, and
    /// stays null when it is not proven, so such a row never counts against anybody.
    /// </summary>
    public static void RunForHistoryAndScheduledRuns(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            ProvenPlatform(
                "ModerationHistoryEntries",
                "Provider",
                "\"SubjectTwitchUserId\"",
                """AND person."UserId" = "ModerationHistoryEntries"."SubjectUserId" """
            )
        );
        migrationBuilder.Sql(
            ProvenPlatform(
                "ScheduledPipelineTasks",
                "TriggeredByPlatform",
                "\"TriggeredByUserId\"",
                samePerson: ""
            )
        );
        NameSubject(migrationBuilder, "moderation_action", "TargetUserId", "Provider");
        NameSubject(migrationBuilder, "user_note", "SubjectTwitchUserId", "SubjectPlatform");

        string idInTrustKey =
            $"substr(\"Configurations\".\"Key\", {PersonConfigKeys.TrustPrefix.Length + 1})";
        NamePlatformInKey(
            migrationBuilder,
            PersonConfigKeys.TrustPrefix,
            OnlyPlatformOf(idInTrustKey, samePerson: "")
        );
        // A ban lands on the channel's own platform, so the channel itself is the proof.
        NamePlatformInKey(
            migrationBuilder,
            PersonConfigKeys.BanPrefix,
            """SELECT c."Provider" FROM "Channels" c WHERE c."Id" = "Configurations"."BroadcasterId" """
        );
    }

    /// <summary>
    /// The rows of the <c>AddPlatformToRedemptions</c> migration. A redemption happens on the channel's own
    /// platform, so the rows of a Kick channel are Kick people and all others stay Twitch.
    /// </summary>
    public static void RunForRedemptions(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(
            """
            UPDATE "Redemptions" SET "Provider" = 'kick'
            WHERE EXISTS (
                SELECT 1 FROM "Channels" c
                WHERE c."Id" = "Redemptions"."BroadcasterId" AND c."Provider" = 'kick');
            """
        );

    /// <summary>
    /// The settings of a person outside Twitch get their platform in the key; every other key stays. A channel
    /// that already has the new key keeps that one, and its old row goes.
    /// </summary>
    private static void NamePlatformInKey(
        MigrationBuilder migrationBuilder,
        string prefix,
        string platform
    )
    {
        string newKey =
            $"'{prefix}' || ({platform}) || ':' || substr(\"Configurations\".\"Key\", {prefix.Length + 1})";
        string isOldKeyOutsideTwitch =
            $"\"Key\" LIKE '{prefix}%' AND \"Key\" NOT LIKE '{prefix}%:%' AND ({platform}) <> 'twitch'";
        migrationBuilder.Sql(
            $"""
            DELETE FROM "Configurations"
            WHERE {isOldKeyOutsideTwitch} AND EXISTS (
                SELECT 1 FROM "Configurations" newer
                WHERE newer."BroadcasterId" = "Configurations"."BroadcasterId" AND newer."Key" = {newKey});
            """
        );
        migrationBuilder.Sql(
            $"""
            UPDATE "Configurations" SET "Key" = {newKey}
            WHERE {isOldKeyOutsideTwitch};
            """
        );
    }

    private static string ProvenPlatform(
        string table,
        string platformColumn,
        string number,
        string samePerson
    ) =>
        $"""
        UPDATE "{table}" SET "{platformColumn}" = ({OnlyPlatformOf(
            $"\"{table}\".{number}",
            samePerson
        )})
        WHERE "{platformColumn}" IS NULL;
        """;

    /// <summary>The one platform where a person holds the number; null when there is none or more than one.</summary>
    private static string OnlyPlatformOf(string number, string samePerson) =>
        $"""
            SELECT CASE WHEN COUNT(DISTINCT person."Provider") = 1 THEN MIN(person."Provider") END FROM (
                SELECT i."UserId", i."Provider", i."ProviderUserId" AS "Number" FROM "UserIdentities" i
                WHERE i."Provider" IN ('twitch', 'kick', 'youtube')
                UNION ALL
                SELECT u."Id", 'twitch', u."TwitchUserId" FROM "Users" u) person
            WHERE person."Number" = {number} {samePerson}
            """;

    /// <summary>The subject of these rows is inside their JSON text, so its platform goes there too.</summary>
    private static void NameSubject(
        MigrationBuilder migrationBuilder,
        string recordType,
        string numberField,
        string platformField
    )
    {
        bool onPostgres = migrationBuilder.ActiveProvider?.Contains("Npgsql") == true;
        string FieldOf(string field) =>
            onPostgres switch
            {
                true => $"(\"Records\".\"Data\"::jsonb ->> '{field}')",
                false => $"json_extract(\"Records\".\"Data\", '$.{field}')",
            };
        string platform = $"({OnlyPlatformOf(FieldOf(numberField), samePerson: "")})";
        string named = onPostgres switch
        {
            true =>
                $"jsonb_set(\"Data\"::jsonb, '{{{platformField}}}', to_jsonb({platform}::text))::text",
            false => $"json_set(\"Data\", '$.{platformField}', {platform})",
        };
        migrationBuilder.Sql(
            $"""
            UPDATE "Records" SET "Data" = {named}
            WHERE "RecordType" = '{recordType}' AND {FieldOf(platformField)} IS NULL
              AND {platform} IS NOT NULL;
            """
        );
    }

    /// <summary>The row holds a bare number: certain when one platform knows it and no Twitch person has it.</summary>
    private static void FromNumber(
        MigrationBuilder migrationBuilder,
        string table,
        string platformColumn,
        string numberColumn
    ) =>
        SetOnlyPlatform(
            migrationBuilder,
            table,
            platformColumn,
            $"""i."ProviderUserId" = "{table}"."{numberColumn}" """,
            $"""u."TwitchUserId" = "{table}"."{numberColumn}" """
        );

    /// <summary>The row also names our own person: certain when that person has the number on one platform.</summary>
    private static void FromPerson(
        MigrationBuilder migrationBuilder,
        string table,
        string platformColumn,
        string personColumn,
        string numberColumn
    ) =>
        SetOnlyPlatform(
            migrationBuilder,
            table,
            platformColumn,
            $"""i."UserId" = "{table}"."{personColumn}" AND i."ProviderUserId" = "{table}"."{numberColumn}" """,
            $"""u."Id" = "{table}"."{personColumn}" AND u."TwitchUserId" = "{table}"."{numberColumn}" """
        );

    private static void SetOnlyPlatform(
        MigrationBuilder migrationBuilder,
        string table,
        string platformColumn,
        string sameIdentity,
        string sameTwitchPerson
    ) =>
        migrationBuilder.Sql(
            $"""
            UPDATE "{table}" SET "{platformColumn}" = (
                SELECT MIN(i."Provider") FROM "UserIdentities" i
                WHERE i."Provider" IN ('twitch', 'kick', 'youtube') AND {sameIdentity})
            WHERE (SELECT COUNT(DISTINCT i."Provider") FROM "UserIdentities" i
                   WHERE i."Provider" IN ('twitch', 'kick', 'youtube') AND {sameIdentity}) = 1
              AND NOT EXISTS (SELECT 1 FROM "Users" u WHERE {sameTwitchPerson});
            """
        );
}
