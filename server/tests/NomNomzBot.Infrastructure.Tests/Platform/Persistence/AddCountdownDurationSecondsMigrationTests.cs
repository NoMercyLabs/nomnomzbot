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

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Infrastructure.Platform.Persistence;
using static NomNomzBot.Infrastructure.Tests.Platform.Persistence.PersonPlatformMigrationStore;

namespace NomNomzBot.Infrastructure.Tests.Platform.Persistence;

/// <summary>
/// The <c>AddCountdownDurationSeconds</c> migration on a real SQLite file. A countdown keeps the length its streamer
/// set, now also in seconds, and no other setting and no other widget changes.
/// </summary>
[Collection("SqliteFileConcurrency")]
public sealed class AddCountdownDurationSecondsMigrationTests : IDisposable
{
    private const string PreviousMigrationId = "20261227160000_AddDiscordLiveFailures";

    private static readonly Guid Countdown = Guid.Parse("0192a000-0000-7000-8000-0000000000e1");
    private static readonly Guid OtherItem = Guid.Parse("0192a000-0000-7000-8000-0000000000e2");

    private readonly PersonPlatformMigrationStore _store = new();

    public void Dispose() => _store.Dispose();

    private static async Task SeedGalleryItemAsync(AppDbContext db, Guid id, string naturalKey) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "WidgetGalleryItems"
                ("Id", "NaturalKey", "Name", "AdminOwned", "AvailableInSaaS", "DefaultEventSubscriptions",
                 "DefaultSettings", "Framework", "InstallCount", "ReviewStatus", "SourceKind", "SourceRevision",
                 "TrustTier", "CreatedAt", "UpdatedAt")
            VALUES ({id}, {naturalKey}, {naturalKey}, 1, 1, '[]', '[]', 'vue', 0, 'approved', 'first_party', 1,
                    'first_party', {Stamp}, {Stamp})
            """
        );

    private static async Task SeedWidgetAsync(
        AppDbContext db,
        Guid galleryItem,
        string name,
        string settings
    ) =>
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Widgets"
                ("Id", "BroadcasterId", "GalleryItemId", "Name", "OverlayToken", "Settings", "EventSubscriptions",
                 "ConfigSchemaVersion", "Framework", "IsEnabled", "Source", "CreatedAt", "UpdatedAt")
            VALUES ({Guid.NewGuid()}, {Broadcaster}, {galleryItem}, {name}, {name}, {settings}, '[]', 1, 'vue', 1,
                    'gallery', {Stamp}, {Stamp})
            """
        );

    [Fact]
    public async Task A_countdown_keeps_its_length_in_seconds_and_nothing_else_changes()
    {
        await _store.MigrateWithOldRowsAsync(
            PreviousMigrationId,
            async old =>
            {
                await SeedGalleryItemAsync(old, Countdown, "countdown_timer");
                await SeedGalleryItemAsync(old, OtherItem, "other_widget");

                await SeedWidgetAsync(
                    old,
                    Countdown,
                    "five minutes",
                    """{"label":"Soon","durationMs":300000}"""
                );
                await SeedWidgetAsync(
                    old,
                    Countdown,
                    "part of a second",
                    """{"durationMs":1500}"""
                );
                await SeedWidgetAsync(old, Countdown, "no length", """{"durationMs":0}""");
                await SeedWidgetAsync(old, Countdown, "never set", """{"label":"Soon"}""");
                await SeedWidgetAsync(old, OtherItem, "other widget", """{"durationMs":300000}""");
            }
        );

        Dictionary<string, string?> settings = await _store.ReadAsync(
            "SELECT \"Name\", \"Settings\" FROM \"Widgets\""
        );

        settings
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, string?>
                {
                    ["five minutes"] =
                        """{"label":"Soon","durationMs":300000,"durationSeconds":300}""",
                    ["part of a second"] = """{"durationMs":1500,"durationSeconds":1.5}""",
                    ["no length"] = """{"durationMs":0,"durationSeconds":0}""",
                    ["never set"] = """{"label":"Soon"}""",
                    ["other widget"] = """{"durationMs":300000}""",
                }
            );
    }
}
