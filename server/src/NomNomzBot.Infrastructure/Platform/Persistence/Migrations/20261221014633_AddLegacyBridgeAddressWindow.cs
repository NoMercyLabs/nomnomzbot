using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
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
                type: "timestamp with time zone",
                nullable: true
            );

            migrationBuilder.AddColumn<DateTime>(
                name: "LegacyBridgeAddressLastUsedAt",
                table: "ObsConnections",
                type: "timestamp with time zone",
                nullable: true
            );

            // A source set up before this deploy keeps its old ?token= address for 60 days from the deploy.
            migrationBuilder.Sql(
                """
                UPDATE "ObsConnections"
                SET "LegacyBridgeAddressAllowedUntil" = now() + interval '60 days'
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
