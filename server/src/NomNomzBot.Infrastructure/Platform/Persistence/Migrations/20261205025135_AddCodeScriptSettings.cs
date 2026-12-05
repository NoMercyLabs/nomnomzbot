using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCodeScriptSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SettingsSchemaJson",
                table: "CodeScriptVersions",
                type: "text",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "SettingsJson",
                table: "CodeScripts",
                type: "text",
                nullable: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "SettingsSchemaJson", table: "CodeScriptVersions");

            migrationBuilder.DropColumn(name: "SettingsJson", table: "CodeScripts");
        }
    }
}
