using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddRaidDefence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "RaidDefenceBurstOpensWave",
                table: "SpamDefensePolicies",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );

            migrationBuilder.AddColumn<bool>(
                name: "RaidDefenceEnabled",
                table: "SpamDefensePolicies",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );

            migrationBuilder.AddColumn<int>(
                name: "RaidDefenceQuietCloseMinutes",
                table: "SpamDefensePolicies",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<bool>(
                name: "RaidDefenceShieldAuto",
                table: "SpamDefensePolicies",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );

            migrationBuilder.AddColumn<int>(
                name: "RaidDefenceWatchMinutes",
                table: "SpamDefensePolicies",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.CreateTable(
                name: "RaidWaves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    BroadcasterId = table.Column<Guid>(
                        type: "TEXT",
                        nullable: false,
                        collation: "NOCASE"
                    ),
                    Provider = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    OpenedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Trigger = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    RaidAssessmentId = table.Column<Guid>(
                        type: "TEXT",
                        nullable: true,
                        collation: "NOCASE"
                    ),
                    State = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    DecidedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastMarkedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ShieldStartedByBot = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RaidWaves", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "RaidWaveMembers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    WaveId = table.Column<Guid>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    PlatformUserId = table.Column<string>(
                        type: "TEXT",
                        maxLength: 50,
                        nullable: false
                    ),
                    Login = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Mark = table.Column<string>(type: "TEXT", maxLength: 30, nullable: false),
                    Sample = table.Column<string>(type: "TEXT", maxLength: 500, nullable: false),
                    SilencedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    RestrictApplied = table.Column<bool>(type: "INTEGER", nullable: false),
                    ReleasedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ReleasedBy = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RaidWaveMembers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RaidWaveMembers_RaidWaves_WaveId",
                        column: x => x.WaveId,
                        principalTable: "RaidWaves",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_RaidWaveMember_Wave_User",
                table: "RaidWaveMembers",
                columns: new[] { "WaveId", "PlatformUserId" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_RaidWave_Broadcaster_State",
                table: "RaidWaves",
                columns: new[] { "BroadcasterId", "State" }
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "RaidWaveMembers");

            migrationBuilder.DropTable(name: "RaidWaves");

            migrationBuilder.DropColumn(
                name: "RaidDefenceBurstOpensWave",
                table: "SpamDefensePolicies"
            );

            migrationBuilder.DropColumn(name: "RaidDefenceEnabled", table: "SpamDefensePolicies");

            migrationBuilder.DropColumn(
                name: "RaidDefenceQuietCloseMinutes",
                table: "SpamDefensePolicies"
            );

            migrationBuilder.DropColumn(
                name: "RaidDefenceShieldAuto",
                table: "SpamDefensePolicies"
            );

            migrationBuilder.DropColumn(
                name: "RaidDefenceWatchMinutes",
                table: "SpamDefensePolicies"
            );
        }
    }
}
