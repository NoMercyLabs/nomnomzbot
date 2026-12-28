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

namespace NomNomzBot.Infrastructure.Platform.Persistence.DataFixes;

/// <summary>
/// Gives every channel its complete platform connection. Both migration sets run it, after the new columns
/// and before the unique index on channel and platform. A second channel of one streamer on the same platform
/// keeps its own connection, so that index cannot fail.
/// </summary>
public static class PlatformConnectionCopySql
{
    /// <summary>A connection whose platform id no channel has is out of use.</summary>
    public const string RetireStrays = """
        UPDATE "PlatformConnections" SET "DeletedAt" = CURRENT_TIMESTAMP
        WHERE "DeletedAt" IS NULL AND NOT EXISTS (
            SELECT 1 FROM "Channels" c
            WHERE c."Provider" = "PlatformConnections"."Provider"
              AND c."ExternalChannelId" = "PlatformConnections"."ExternalChannelId");
        """;

    /// <summary>The new row takes the id of its channel: unique, and the same on both databases.</summary>
    public const string AddMissing = """
        INSERT INTO "PlatformConnections"
            ("Id", "ChannelId", "Provider", "ExternalChannelId", "DisplayName", "IsPrimary", "IsLive",
             "CreatedAt", "UpdatedAt")
        SELECT c."Id", c."Id", c."Provider", c."ExternalChannelId",
               CASE WHEN c."Provider" = 'twitch' THEN COALESCE(u."DisplayName", c."Name") ELSE c."Name" END,
               TRUE, c."IsLive", c."CreatedAt", c."UpdatedAt"
        FROM "Channels" c LEFT JOIN "Users" u ON u."Id" = c."OwnerUserId"
        WHERE NOT EXISTS (
            SELECT 1 FROM "PlatformConnections" p
            WHERE p."Provider" = c."Provider" AND p."ExternalChannelId" = c."ExternalChannelId");
        """;

    /// <summary>
    /// The main channel is the Twitch one, then the oldest, as <c>OwnedChannels.MainFirst</c> says. When more
    /// rows share one platform id (possible after a way back), only one of them, a live one first, comes in use.
    /// </summary>
    public const string Complete = """
        UPDATE "PlatformConnections" SET
            "ChannelId" = COALESCE(s."MainId", s."Id"),
            "FormerChannelId" = CASE WHEN s."MainId" IS NULL THEN NULL ELSE s."Id" END,
            "IsPrimary" = (s."MainId" IS NULL),
            "Login" = s."Name",
            "State" = CASE WHEN s."IsOnboarded" THEN 'connected' ELSE 'opened_by_moderator' END,
            "ConnectedAt" = CASE WHEN s."IsOnboarded" THEN COALESCE(s."BotJoinedAt", s."CreatedAt") END,
            "IsLive" = s."IsLive", "Title" = s."Title", "GameId" = s."GameId", "GameName" = s."GameName",
            "Language" = s."Language", "StreamDelay" = s."StreamDelay", "Tags" = s."Tags",
            "ContentLabels" = s."ContentLabels", "IsBrandedContent" = s."IsBrandedContent",
            "BotJoinedAt" = s."BotJoinedAt", "BotIsModerator" = s."BotIsModerator",
            "BotModeratorStatusBotUserId" = s."BotModeratorStatusBotUserId",
            "BotModeratorStatusChangedAt" = s."BotModeratorStatusChangedAt",
            "BotModeratorRemovedAt" = s."BotModeratorRemovedAt", "BotChoice" = s."BotChoice",
            "RewardsSyncedAt" = s."RewardsSyncedAt", "DeletedAt" = s."DeletedAt"
        FROM (
            SELECT c.*, linked."MainId"
            FROM "Channels" c LEFT JOIN (
                SELECT o."Id",
                       FIRST_VALUE(o."Id") OVER (PARTITION BY o."OwnerUserId" ORDER BY
                           CASE WHEN o."Provider" = 'twitch' THEN 0 ELSE 1 END, o."CreatedAt", o."Id") AS "MainId",
                       ROW_NUMBER() OVER (PARTITION BY o."OwnerUserId", o."Provider"
                           ORDER BY o."CreatedAt", o."Id") AS "Place"
                FROM "Channels" o WHERE o."DeletedAt" IS NULL
            ) linked ON linked."Id" = c."Id" AND linked."Place" = 1 AND linked."MainId" <> c."Id"
        ) s
        WHERE "PlatformConnections"."Provider" = s."Provider"
          AND "PlatformConnections"."ExternalChannelId" = s."ExternalChannelId"
          AND "PlatformConnections"."Id" = (
              SELECT p."Id" FROM "PlatformConnections" p
              WHERE p."Provider" = s."Provider" AND p."ExternalChannelId" = s."ExternalChannelId"
              ORDER BY CASE WHEN p."DeletedAt" IS NULL THEN 0 ELSE 1 END, p."CreatedAt", p."Id" LIMIT 1);
        """;

    /// <summary>The way back: a linked platform hangs under its own channel row again.</summary>
    public const string Undo = """
        UPDATE "PlatformConnections" SET "ChannelId" = "FormerChannelId" WHERE "FormerChannelId" IS NOT NULL;
        """;
}
