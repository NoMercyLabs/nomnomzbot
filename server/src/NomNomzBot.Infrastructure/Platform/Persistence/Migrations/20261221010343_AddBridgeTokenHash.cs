using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBridgeTokenHash : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BridgeTokenHash",
                table: "VtsConnections",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "PreviousBridgeTokenExpiresAt",
                table: "VtsConnections",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "PreviousBridgeTokenHash",
                table: "VtsConnections",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "BridgeTokenHash",
                table: "ObsConnections",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "PreviousBridgeTokenExpiresAt",
                table: "ObsConnections",
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "PreviousBridgeTokenHash",
                table: "ObsConnections",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_VtsConnections_BridgeTokenHash",
                table: "VtsConnections",
                column: "BridgeTokenHash",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_VtsConnections_PreviousBridgeTokenHash",
                table: "VtsConnections",
                column: "PreviousBridgeTokenHash"
            );

            migrationBuilder.CreateIndex(
                name: "IX_ObsConnections_BridgeTokenHash",
                table: "ObsConnections",
                column: "BridgeTokenHash",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_ObsConnections_PreviousBridgeTokenHash",
                table: "ObsConnections",
                column: "PreviousBridgeTokenHash"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VtsConnections_BridgeTokenHash",
                table: "VtsConnections"
            );

            migrationBuilder.DropIndex(
                name: "IX_VtsConnections_PreviousBridgeTokenHash",
                table: "VtsConnections"
            );

            migrationBuilder.DropIndex(
                name: "IX_ObsConnections_BridgeTokenHash",
                table: "ObsConnections"
            );

            migrationBuilder.DropIndex(
                name: "IX_ObsConnections_PreviousBridgeTokenHash",
                table: "ObsConnections"
            );

            migrationBuilder.DropColumn(name: "BridgeTokenHash", table: "VtsConnections");

            migrationBuilder.DropColumn(
                name: "PreviousBridgeTokenExpiresAt",
                table: "VtsConnections"
            );

            migrationBuilder.DropColumn(name: "PreviousBridgeTokenHash", table: "VtsConnections");

            migrationBuilder.DropColumn(name: "BridgeTokenHash", table: "ObsConnections");

            migrationBuilder.DropColumn(
                name: "PreviousBridgeTokenExpiresAt",
                table: "ObsConnections"
            );

            migrationBuilder.DropColumn(name: "PreviousBridgeTokenHash", table: "ObsConnections");
        }
    }
}
