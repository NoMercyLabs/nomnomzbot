using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddIntegrationTokenReadLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IntegrationTokenReadLogs",
                columns: table => new
                {
                    Id = table
                        .Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ConnectionId = table.Column<Guid>(
                        type: "TEXT",
                        nullable: false,
                        collation: "NOCASE"
                    ),
                    BroadcasterId = table.Column<Guid>(
                        type: "TEXT",
                        nullable: true,
                        collation: "NOCASE"
                    ),
                    Provider = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    TokenType = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ActorKind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ActorUserId = table.Column<Guid>(
                        type: "TEXT",
                        nullable: true,
                        collation: "NOCASE"
                    ),
                    ActorTokenId = table.Column<string>(
                        type: "TEXT",
                        maxLength: 100,
                        nullable: true
                    ),
                    OccurredAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationTokenReadLogs", x => x.Id);
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationTokenReadLogs_ConnectionId_OccurredAt",
                table: "IntegrationTokenReadLogs",
                columns: new[] { "ConnectionId", "OccurredAt" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationTokenReadLogs_OccurredAt",
                table: "IntegrationTokenReadLogs",
                column: "OccurredAt"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "IntegrationTokenReadLogs");
        }
    }
}
