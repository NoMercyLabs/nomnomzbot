using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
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
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "RequesterPlatform",
                table: "TtsUsageRecords",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "RequesterPlatform",
                table: "TtsApprovalQueueEntries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "Records",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "ModerationQueueItems",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "twitch"
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "MediaShareRequests",
                type: "character varying(20)",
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
