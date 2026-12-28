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

using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NomNomzBot.Infrastructure.Platform.Persistence.DataFixes;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CompletePlatformConnections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlatformConnection_Provider_ExternalChannelId",
                table: "PlatformConnections"
            );

            migrationBuilder.AddColumn<string>(
                name: "BotChoice",
                table: "PlatformConnections",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true
            );

            migrationBuilder.AddColumn<bool>(
                name: "BotIsModerator",
                table: "PlatformConnections",
                type: "boolean",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "BotJoinedAt",
                table: "PlatformConnections",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "BotModeratorRemovedAt",
                table: "PlatformConnections",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "BotModeratorStatusBotUserId",
                table: "PlatformConnections",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "BotModeratorStatusChangedAt",
                table: "PlatformConnections",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "ConnectedAt",
                table: "PlatformConnections",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "ContentLabels",
                table: "PlatformConnections",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb"
            );

            migrationBuilder.AddColumn<Guid>(
                name: "FormerChannelId",
                table: "PlatformConnections",
                type: "uuid",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "GameId",
                table: "PlatformConnections",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "GameName",
                table: "PlatformConnections",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true
            );

            migrationBuilder.AddColumn<bool>(
                name: "IsBrandedContent",
                table: "PlatformConnections",
                type: "boolean",
                nullable: false,
                defaultValue: false
            );

            migrationBuilder.AddColumn<string>(
                name: "Language",
                table: "PlatformConnections",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "Login",
                table: "PlatformConnections",
                type: "character varying(255)",
                maxLength: 255,
                nullable: false,
                defaultValue: ""
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "RewardsSyncedAt",
                table: "PlatformConnections",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "PlatformConnections",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "connected"
            );

            migrationBuilder.AddColumn<int>(
                name: "StreamDelay",
                table: "PlatformConnections",
                type: "integer",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<string>(
                name: "Tags",
                table: "PlatformConnections",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb"
            );

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "PlatformConnections",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true
            );

            migrationBuilder.Sql(PlatformConnectionCopySql.RetireStrays);
            migrationBuilder.Sql(PlatformConnectionCopySql.AddMissing);
            migrationBuilder.Sql(PlatformConnectionCopySql.Complete);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformConnection_ChannelId_Provider",
                table: "PlatformConnections",
                columns: new[] { "ChannelId", "Provider" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL"
            );

            migrationBuilder.CreateIndex(
                name: "IX_PlatformConnection_Provider_ExternalChannelId",
                table: "PlatformConnections",
                columns: new[] { "Provider", "ExternalChannelId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PlatformConnection_ChannelId_Provider",
                table: "PlatformConnections"
            );

            // The unique index on the platform id keeps its filter: without it, a retired row that shares its
            // platform id with a live one would stop the way back. The previous version works with both.
            migrationBuilder.Sql(PlatformConnectionCopySql.Undo);

            migrationBuilder.DropColumn(name: "BotChoice", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "BotIsModerator", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "BotJoinedAt", table: "PlatformConnections");

            migrationBuilder.DropColumn(
                name: "BotModeratorRemovedAt",
                table: "PlatformConnections"
            );

            migrationBuilder.DropColumn(
                name: "BotModeratorStatusBotUserId",
                table: "PlatformConnections"
            );

            migrationBuilder.DropColumn(
                name: "BotModeratorStatusChangedAt",
                table: "PlatformConnections"
            );

            migrationBuilder.DropColumn(name: "ConnectedAt", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "ContentLabels", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "FormerChannelId", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "GameId", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "GameName", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "IsBrandedContent", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "Language", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "Login", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "RewardsSyncedAt", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "State", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "StreamDelay", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "Tags", table: "PlatformConnections");

            migrationBuilder.DropColumn(name: "Title", table: "PlatformConnections");
        }
    }
}
