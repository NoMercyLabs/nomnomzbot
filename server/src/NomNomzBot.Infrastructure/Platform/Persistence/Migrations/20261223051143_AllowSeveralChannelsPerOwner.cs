using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AllowSeveralChannelsPerOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Channel_OwnerUserId", table: "Channels");

            migrationBuilder.CreateIndex(
                name: "IX_Channel_OwnerUserId",
                table: "Channels",
                column: "OwnerUserId"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_Channel_OwnerUserId", table: "Channels");

            migrationBuilder.CreateIndex(
                name: "IX_Channel_OwnerUserId",
                table: "Channels",
                column: "OwnerUserId",
                unique: true
            );
        }
    }
}
