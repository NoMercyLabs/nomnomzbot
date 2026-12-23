using Microsoft.EntityFrameworkCore.Migrations;
using NomNomzBot.Infrastructure.Platform.Persistence;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformToPersonRows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserTtsVoice_BroadcasterId_UserId",
                table: "UserTtsVoices"
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "UserTtsVoices",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "RequesterPlatform",
                table: "TtsUsageRecords",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "RequesterPlatform",
                table: "TtsApprovalQueueEntries",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "Records",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "ModerationQueueItems",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "MediaShareRequests",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            PersonPlatformBackfill.Run(migrationBuilder);

            migrationBuilder.CreateIndex(
                name: "IX_UserTtsVoice_BroadcasterId_Provider_UserId",
                table: "UserTtsVoices",
                columns: new[] { "BroadcasterId", "Provider", "UserId" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserTtsVoice_BroadcasterId_Provider_UserId",
                table: "UserTtsVoices"
            );

            migrationBuilder.DropColumn(name: "Provider", table: "UserTtsVoices");

            migrationBuilder.DropColumn(name: "RequesterPlatform", table: "TtsUsageRecords");

            migrationBuilder.DropColumn(
                name: "RequesterPlatform",
                table: "TtsApprovalQueueEntries"
            );

            migrationBuilder.DropColumn(name: "Provider", table: "Records");

            migrationBuilder.DropColumn(name: "Provider", table: "ModerationQueueItems");

            migrationBuilder.DropColumn(name: "Provider", table: "MediaShareRequests");

            migrationBuilder.CreateIndex(
                name: "IX_UserTtsVoice_BroadcasterId_UserId",
                table: "UserTtsVoices",
                columns: new[] { "BroadcasterId", "UserId" },
                unique: true
            );
        }
    }
}
