using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddAdSchedulePolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AdSchedulePolicies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    BroadcasterId = table.Column<Guid>(
                        type: "TEXT",
                        nullable: false,
                        collation: "NOCASE"
                    ),
                    Mode = table.Column<int>(type: "INTEGER", nullable: false),
                    FullModeOptIn = table.Column<bool>(type: "INTEGER", nullable: false),
                    BusyMessagesPerMinute = table.Column<int>(type: "INTEGER", nullable: false),
                    QuietMessagesPerMinute = table.Column<int>(type: "INTEGER", nullable: false),
                    HoldOffMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                    MaxSnoozesPerStream = table.Column<int>(type: "INTEGER", nullable: false),
                    HoldOffOnRaid = table.Column<bool>(type: "INTEGER", nullable: false),
                    HoldOffOnHypeTrain = table.Column<bool>(type: "INTEGER", nullable: false),
                    HoldOffOnSubBurst = table.Column<bool>(type: "INTEGER", nullable: false),
                    HoldOffOnGoal = table.Column<bool>(type: "INTEGER", nullable: false),
                    SnoozesUsed = table.Column<int>(type: "INTEGER", nullable: false),
                    SnoozesStreamStart = table.Column<long>(type: "INTEGER", nullable: true),
                    LastDecision = table.Column<string>(
                        type: "TEXT",
                        maxLength: 40,
                        nullable: true
                    ),
                    LastDecisionReason = table.Column<string>(
                        type: "TEXT",
                        maxLength: 120,
                        nullable: true
                    ),
                    LastDecisionAt = table.Column<long>(type: "INTEGER", nullable: true),
                    LastError = table.Column<string>(type: "TEXT", maxLength: 40, nullable: true),
                    LastErrorAt = table.Column<long>(type: "INTEGER", nullable: true),
                    ErrorBlocked = table.Column<bool>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AdSchedulePolicies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AdSchedulePolicies_Channels_BroadcasterId",
                        column: x => x.BroadcasterId,
                        principalTable: "Channels",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_AdSchedulePolicies_BroadcasterId",
                table: "AdSchedulePolicies",
                column: "BroadcasterId",
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AdSchedulePolicies");
        }
    }
}
