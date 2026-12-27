using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FreeDeletedSoundClipNames : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SoundClips_BroadcasterId_Name",
                table: "SoundClips"
            );

            migrationBuilder.DropIndex(
                name: "IX_SoundClips_BroadcasterId_TriggerWord",
                table: "SoundClips"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SoundClips_BroadcasterId_Name",
                table: "SoundClips",
                columns: new[] { "BroadcasterId", "Name" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SoundClips_BroadcasterId_TriggerWord",
                table: "SoundClips",
                columns: new[] { "BroadcasterId", "TriggerWord" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_SoundClips_BroadcasterId_Name",
                table: "SoundClips"
            );

            migrationBuilder.DropIndex(
                name: "IX_SoundClips_BroadcasterId_TriggerWord",
                table: "SoundClips"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SoundClips_BroadcasterId_Name",
                table: "SoundClips",
                columns: new[] { "BroadcasterId", "Name" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_SoundClips_BroadcasterId_TriggerWord",
                table: "SoundClips",
                columns: new[] { "BroadcasterId", "TriggerWord" },
                unique: true
            );
        }
    }
}
