using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddTtsApprovalQueueRedemption : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RedemptionId",
                table: "TtsApprovalQueueEntries",
                type: "TEXT",
                maxLength: 64,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "RewardId",
                table: "TtsApprovalQueueEntries",
                type: "TEXT",
                maxLength: 64,
                nullable: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "RedemptionId", table: "TtsApprovalQueueEntries");

            migrationBuilder.DropColumn(name: "RewardId", table: "TtsApprovalQueueEntries");
        }
    }
}
