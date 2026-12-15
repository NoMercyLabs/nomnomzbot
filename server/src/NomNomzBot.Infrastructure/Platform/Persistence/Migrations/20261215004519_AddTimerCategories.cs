using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using NomNomzBot.Domain.Commands.ValueObjects;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTimerCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<TimerCategory>>(
                name: "Categories",
                table: "Timers",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Categories", table: "Timers");
        }
    }
}
