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

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCountdownDurationSeconds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Settings is JSON in a text column. The old durationMs stays: the old server and a copy with its own
            // code still read it. The countdown rows are picked first, so no other widget's text is cast.
            migrationBuilder.Sql(
                """
                WITH countdowns AS MATERIALIZED (
                    SELECT widget."Id", widget."Settings"::jsonb AS settings
                    FROM "Widgets" AS widget
                    JOIN "WidgetGalleryItems" AS item ON item."Id" = widget."GalleryItemId"
                    WHERE item."NaturalKey" = 'countdown_timer'
                )
                UPDATE "Widgets" AS widget
                SET "Settings" = (countdowns.settings || jsonb_build_object(
                    'durationSeconds',
                    trim_scale((countdowns.settings ->> 'durationMs')::numeric / 1000)
                ))::text
                FROM countdowns
                WHERE widget."Id" = countdowns."Id"
                  AND jsonb_typeof(countdowns.settings -> 'durationMs') = 'number'
                  AND countdowns.settings -> 'durationSeconds' IS NULL;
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
