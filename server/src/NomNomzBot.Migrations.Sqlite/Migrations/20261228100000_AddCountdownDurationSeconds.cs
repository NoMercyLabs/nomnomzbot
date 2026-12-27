// -----------------------------------------------------------------------------
//  Copyright (c) NoMercy Labs.
//
//  This file is part of NomNomzBot. You may use, change and share it for free,
//  for any noncommercial purpose, under the PolyForm Noncommercial License
//  1.0.0. You may not earn money with it. Distributed WITHOUT ANY WARRANTY.
//  See LICENSE for details, and TRADEMARKS.md for the name and logo.
//
//  SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Migrations.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCountdownDurationSeconds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Settings is JSON in a text column. The old durationMs stays: the old server and a copy with its own
            // code still read it. Whole seconds stay whole numbers; only a part of a second makes a fraction.
            migrationBuilder.Sql(
                """
                UPDATE "Widgets"
                SET "Settings" = json_set(
                    "Settings",
                    '$.durationSeconds',
                    CASE json_extract("Settings", '$.durationMs') % 1000
                        WHEN 0 THEN json_extract("Settings", '$.durationMs') / 1000
                        ELSE json_extract("Settings", '$.durationMs') / 1000.0
                    END
                )
                WHERE "GalleryItemId" IN (
                      SELECT "Id" FROM "WidgetGalleryItems" WHERE "NaturalKey" = 'countdown_timer'
                  )
                  AND json_type("Settings", '$.durationMs') IN ('integer', 'real')
                  AND json_type("Settings", '$.durationSeconds') IS NULL;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing to undo: durationMs was never changed, and older code ignores durationSeconds.
        }
    }
}
