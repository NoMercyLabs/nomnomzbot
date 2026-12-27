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
    public partial class AddDiscordLiveFailures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PostedContent",
                table: "DiscordNotificationDispatches",
                type: "text",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "LastError",
                table: "DiscordLiveRoleConfigs",
                type: "text",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "LastErrorAt",
                table: "DiscordLiveRoleConfigs",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "LastErrorCode",
                table: "DiscordLiveRoleConfigs",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PostedContent",
                table: "DiscordNotificationDispatches"
            );

            migrationBuilder.DropColumn(name: "LastError", table: "DiscordLiveRoleConfigs");

            migrationBuilder.DropColumn(name: "LastErrorAt", table: "DiscordLiveRoleConfigs");

            migrationBuilder.DropColumn(name: "LastErrorCode", table: "DiscordLiveRoleConfigs");
        }
    }
}
