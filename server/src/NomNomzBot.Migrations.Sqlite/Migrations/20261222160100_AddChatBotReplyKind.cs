using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddChatBotReplyKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AnswersMessageId",
                table: "ChatMessages",
                type: "TEXT",
                maxLength: 255,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "BotReplyKind",
                table: "ChatMessages",
                type: "TEXT",
                maxLength: 20,
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "CommandOutcomeJson",
                table: "ChatMessages",
                type: "TEXT",
                nullable: true
            );

            migrationBuilder.AddColumn<string>(
                name: "ReplyKind",
                table: "Commands",
                type: "TEXT",
                maxLength: 20,
                nullable: false,
                defaultValue: "need_to_know"
            );

            // The fun-command presets are jokes and games, so their replies are fun from the start.
            migrationBuilder.Sql(
                "UPDATE \"Commands\" SET \"ReplyKind\" = 'fun' WHERE \"PresetKey\" IS NOT NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "AnswersMessageId", table: "ChatMessages");

            migrationBuilder.DropColumn(name: "BotReplyKind", table: "ChatMessages");

            migrationBuilder.DropColumn(name: "CommandOutcomeJson", table: "ChatMessages");

            migrationBuilder.DropColumn(name: "ReplyKind", table: "Commands");
        }
    }
}
