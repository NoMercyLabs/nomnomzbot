using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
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
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BroadcasterId = table.Column<Guid>(type: "uuid", nullable: false),
                    Mode = table.Column<int>(type: "integer", nullable: false),
                    FullModeOptIn = table.Column<bool>(type: "boolean", nullable: false),
                    BusyMessagesPerMinute = table.Column<int>(type: "integer", nullable: false),
                    QuietMessagesPerMinute = table.Column<int>(type: "integer", nullable: false),
                    HoldOffMinutes = table.Column<int>(type: "integer", nullable: false),
                    MaxSnoozesPerStream = table.Column<int>(type: "integer", nullable: false),
                    HoldOffOnRaid = table.Column<bool>(type: "boolean", nullable: false),
                    HoldOffOnHypeTrain = table.Column<bool>(type: "boolean", nullable: false),
                    HoldOffOnSubBurst = table.Column<bool>(type: "boolean", nullable: false),
                    HoldOffOnGoal = table.Column<bool>(type: "boolean", nullable: false),
                    SnoozesUsed = table.Column<int>(type: "integer", nullable: false),
                    SnoozesStreamStart = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                    LastDecision = table.Column<string>(
                        type: "character varying(40)",
                        maxLength: 40,
                        nullable: true
                    ),
                    LastDecisionReason = table.Column<string>(
                        type: "character varying(120)",
                        maxLength: 120,
                        nullable: true
                    ),
                    LastDecisionAt = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                    LastError = table.Column<string>(
                        type: "character varying(40)",
                        maxLength: 40,
                        nullable: true
                    ),
                    LastErrorAt = table.Column<DateTimeOffset>(
                        type: "timestamp with time zone",
                        nullable: true
                    ),
                    ErrorBlocked = table.Column<bool>(type: "boolean", nullable: false),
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
