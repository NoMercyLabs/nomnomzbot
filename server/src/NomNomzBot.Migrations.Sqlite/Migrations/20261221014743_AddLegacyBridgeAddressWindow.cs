using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddLegacyBridgeAddressWindow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LegacyBridgeAddressAllowedUntil",
                table: "ObsConnections",
                type: "TEXT",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "LegacyBridgeAddressLastUsedAt",
                table: "ObsConnections",
                type: "TEXT",
                nullable: true
            );

            // A source set up before this deploy keeps its old ?token= address for 60 days from the deploy.
            // The text has EF Core's SQLite DateTime shape, so the model reads it back as UTC.
            migrationBuilder.Sql(
                """
                UPDATE "ObsConnections"
                SET "LegacyBridgeAddressAllowedUntil" = strftime('%Y-%m-%d %H:%M:%S', 'now', '+60 days')
                WHERE "BridgeToken" IS NOT NULL OR "BridgeTokenHash" IS NOT NULL;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LegacyBridgeAddressAllowedUntil",
                table: "ObsConnections"
            );

            migrationBuilder.DropColumn(
                name: "LegacyBridgeAddressLastUsedAt",
                table: "ObsConnections"
            );
        }
    }
}
