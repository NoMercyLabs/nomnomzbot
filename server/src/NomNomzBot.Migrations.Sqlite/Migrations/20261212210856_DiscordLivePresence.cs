using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class DiscordLivePresence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PostLiveMembers",
                table: "DiscordGuildConnections",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );

            migrationBuilder.CreateTable(
                name: "DiscordPresencePosts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    BroadcasterId = table.Column<Guid>(
                        type: "TEXT",
                        nullable: false,
                        collation: "NOCASE"
                    ),
                    GuildConnectionId = table.Column<Guid>(
                        type: "TEXT",
                        nullable: false,
                        collation: "NOCASE"
                    ),
                    DiscordUserId = table.Column<string>(
                        type: "TEXT",
                        maxLength: 50,
                        nullable: false
                    ),
                    TwitchLogin = table.Column<string>(
                        type: "TEXT",
                        maxLength: 50,
                        nullable: false
                    ),
                    StreamKey = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    Status = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    RoleApplied = table.Column<bool>(type: "INTEGER", nullable: false),
                    PostedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscordPresencePosts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscordPresencePosts_Channels_BroadcasterId",
                        column: x => x.BroadcasterId,
                        principalTable: "Channels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_DiscordPresencePosts_DiscordGuildConnections_GuildConnectionId",
                        column: x => x.GuildConnectionId,
                        principalTable: "DiscordGuildConnections",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_DiscordPresencePosts_BroadcasterId",
                table: "DiscordPresencePosts",
                column: "BroadcasterId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_DiscordPresencePosts_GuildConnectionId_DiscordUserId_PostedAt",
                table: "DiscordPresencePosts",
                columns: new[] { "GuildConnectionId", "DiscordUserId", "PostedAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_DiscordPresencePosts_GuildConnectionId_DiscordUserId_StreamKey",
                table: "DiscordPresencePosts",
                columns: new[] { "GuildConnectionId", "DiscordUserId", "StreamKey" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "DiscordPresencePosts");

            migrationBuilder.DropColumn(name: "PostLiveMembers", table: "DiscordGuildConnections");
        }
    }
}
