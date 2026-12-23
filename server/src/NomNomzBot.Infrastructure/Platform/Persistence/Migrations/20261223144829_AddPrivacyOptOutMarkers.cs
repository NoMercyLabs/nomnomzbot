using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPrivacyOptOutMarkers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AnalyticsOptOutFromPrivacy",
                table: "ViewerProfiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PrivacyOptOutEverywhere",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "HeldByPrivacy",
                table: "LeaderboardOptOuts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "WithoutOwnChoice",
                table: "LeaderboardOptOuts",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnalyticsOptOutFromPrivacy",
                table: "ViewerProfiles");

            migrationBuilder.DropColumn(
                name: "PrivacyOptOutEverywhere",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "HeldByPrivacy",
                table: "LeaderboardOptOuts");

            migrationBuilder.DropColumn(
                name: "WithoutOwnChoice",
                table: "LeaderboardOptOuts");
        }
    }
}
