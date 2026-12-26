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

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddChannelBotChoice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BotChoice",
                table: "Channels",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true
            );

            // A running channel keeps the voice it had. A channel that never started picks one itself.
            migrationBuilder.Sql(
                """
                UPDATE "Channels" AS c
                SET "BotChoice" = CASE
                    WHEN EXISTS (
                        SELECT 1
                        FROM "ChannelBotAuthorizations" a
                        JOIN "BotAccounts" b ON b."Id" = a."BotAccountId"
                        WHERE a."BroadcasterId" = c."Id" AND a."IsActive" AND a."DeletedAt" IS NULL
                            AND b."IsActive" AND b."DeletedAt" IS NULL
                            AND b."Platform" = 'twitch' AND b."IdentityType" = 'custom'
                    ) THEN 'own'
                    WHEN EXISTS (
                        SELECT 1
                        FROM "BotAccounts" s
                        WHERE s."IdentityType" = 'shared' AND s."Platform" = 'twitch' AND s."IsActive"
                            AND s."DeletedAt" IS NULL AND s."ConnectionId" IS NOT NULL
                    ) THEN 'shared'
                    ELSE 'streamer'
                END
                WHERE c."IsOnboarded" AND c."DeletedAt" IS NULL AND c."Provider" = 'twitch';
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "BotChoice", table: "Channels");
        }
    }
}
