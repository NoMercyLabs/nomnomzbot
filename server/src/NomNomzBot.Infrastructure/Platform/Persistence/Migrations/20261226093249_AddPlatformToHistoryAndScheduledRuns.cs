using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformToHistoryAndScheduledRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "TriggeredByPlatform",
                table: "ScheduledPipelineTasks",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "ModerationHistoryEntries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true
            );

            PersonPlatformBackfill.RunForHistoryAndScheduledRuns(migrationBuilder);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TriggeredByPlatform",
                table: "ScheduledPipelineTasks"
            );

            migrationBuilder.DropColumn(name: "Provider", table: "ModerationHistoryEntries");
        }
    }
}
