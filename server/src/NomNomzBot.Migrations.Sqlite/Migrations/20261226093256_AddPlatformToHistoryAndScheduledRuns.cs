using Microsoft.EntityFrameworkCore.Migrations;
using NomNomzBot.Infrastructure.Platform.Persistence;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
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
                type: "TEXT",
                maxLength: 20,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "Provider",
                table: "ModerationHistoryEntries",
                type: "TEXT",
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
