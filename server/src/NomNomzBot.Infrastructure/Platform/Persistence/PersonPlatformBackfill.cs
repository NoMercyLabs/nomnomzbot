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
