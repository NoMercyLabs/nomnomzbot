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
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Proves the first-party widget catalogue seeder writes the first-party overlay widgets (the thirteen spec §1.1
/// items, the two live-game overlays drop_game/raffle, the four extra event overlays
/// recent_followers/sub_train/socials/top_cheerers) as global gallery items — each a verified,
/// SaaS-available <c>vue</c> in-repo item carrying its real SFC source — and that a re-seed is idempotent: it
/// refreshes source/metadata in place while preserving each row's <c>Id</c> and <c>InstallCount</c>, never
/// duplicating. Runs on the real relational SQLite harness with the production
/// <see cref="WidgetGalleryItemConfiguration"/> so the JSON converters on the settings/subscription columns are
/// exercised.
/// </summary>
public sealed class FirstPartyWidgetCatalogueSeederTests
{
    private static readonly string[] ExpectedKeys =
    [
        "alerts",
        "goal_bar",
        "labels",
        "drop_game",
        "raffle",
        "recent_followers",
        "sub_train",
        "socials",
        "top_cheerers",
        "event_ticker",
        "chat_box",
        "now_playing",
        "sr_queue",
        "media_share",
        "audio",
        "music_player",
        "tts_caption",
        "stage",
        "media_pop",
        "poll_prediction",
        "redemption_alert",
        "countdown_timer",
        "emote_wall",
        "custom_data",
        "lucky_feather",
        "raid_recap",
        "shoutout_clip",
        "scene_starting",
        "scene_brb",
        "scene_ending",
        "camera_frame",
    ];

    private const string AssetPrefix = "NomNomzBot.Infrastructure.Content.Widgets.Assets.";

    [Fact]
    public void Every_embedded_widget_source_has_a_catalogue_entry_and_back()
    {
        string[] assetKeys =
        [
            .. typeof(FirstPartyWidgetCatalogueSeeder)
                .Assembly.GetManifestResourceNames()
                .Where(name => name.StartsWith(AssetPrefix) && name.EndsWith(".vue"))
                .Select(name => name[AssetPrefix.Length..^".vue".Length]),
        ];

        // A source with no catalogue entry is never seeded, so the gallery and the editor cannot open it.
        FirstPartyWidgetCatalogue
            .All.Select(definition => definition.Key)
            .Should()
            .BeEquivalentTo(assetKeys);
    }

    private static async Task SeedAsync(WidgetSqliteTestDatabase database)
    {
        await using WidgetTestDbContext db = database.NewContext();
        await new FirstPartyWidgetCatalogueSeeder(db).SeedAsync();
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Seeds_every_first_party_vue_widget_with_its_real_source()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();

        await SeedAsync(database);

        await using WidgetTestDbContext db = database.NewContext();
        List<WidgetGalleryItem> items = await db.WidgetGalleryItems.ToListAsync();

        items.Should().HaveCount(ExpectedKeys.Length);
        items.Select(i => i.NaturalKey).Should().BeEquivalentTo(ExpectedKeys);

        // Every seeded item is a verified, SaaS-available, platform-owned in-repo Vue widget with real source.
        items.Should().OnlyContain(i => i.Framework == "vue");
        items.Should().OnlyContain(i => i.TrustTier == "first_party");
        items.Should().OnlyContain(i => i.SourceKind == "in_repo");
        items.Should().OnlyContain(i => i.ReviewStatus == "verified");
        items.Should().OnlyContain(i => i.AvailableInSaaS);
        items.Should().OnlyContain(i => i.SubmitterUserId == null);
        items.Should().OnlyContain(i => i.InstallCount == 0);
        items
            .Should()
            .OnlyContain(i => !string.IsNullOrWhiteSpace(i.Name) && i.Description != null);

        // The source is the actual embedded SFC, not a placeholder.
        WidgetGalleryItem alerts = items.Single(i => i.NaturalKey == "alerts");
        alerts.SourceCode.Should().NotBeNullOrWhiteSpace();
        alerts.SourceCode!.Should().Contain("<script setup").And.Contain("<template>");

        // The item's declared config keys are all present in its DefaultSettings.
        alerts
            .DefaultSettings.Keys.Should()
            .Contain([
                "events",
                "textTemplate",
                "durationMs",
                "minBits",
                "minGiftCount",
                "minAmount",
                "accentColor",
            ]);

        // The default event subscriptions carry the alert types the widget renders.
        alerts
            .DefaultEventSubscriptions.Should()
            .Contain("follow")
            .And.Contain("cheer")
            .And.Contain("supporter.tip");
    }

    [Fact]
    public async Task Re_seed_is_idempotent_and_preserves_id_and_install_count()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();

        await SeedAsync(database);

        // Capture the seeded ids and simulate real installs bumping the count on one item.
        Dictionary<string, Guid> idsByKey;
        await using (WidgetTestDbContext db = database.NewContext())
        {
            List<WidgetGalleryItem> seeded = await db.WidgetGalleryItems.ToListAsync();
            idsByKey = seeded.ToDictionary(i => i.NaturalKey!, i => i.Id);

            WidgetGalleryItem alerts = seeded.Single(i => i.NaturalKey == "alerts");
            alerts.InstallCount = 7;
            await db.SaveChangesAsync();
        }

        // Re-run the seeder over the already-seeded catalogue.
        await SeedAsync(database);

        await using WidgetTestDbContext read = database.NewContext();
        List<WidgetGalleryItem> after = await read.WidgetGalleryItems.ToListAsync();

        // No duplicates — still exactly one row per natural key, with the same ids.
        after.Should().HaveCount(ExpectedKeys.Length);
        after.ToDictionary(i => i.NaturalKey!, i => i.Id).Should().BeEquivalentTo(idsByKey);

        // The install count set between seeds survived the re-seed (metadata refreshed, counters preserved).
        after.Single(i => i.NaturalKey == "alerts").InstallCount.Should().Be(7);

        // Re-seeding over IDENTICAL in-repo source never bumps the revision — only an actual source change does.
        after.Should().OnlyContain(i => i.SourceRevision == 1);
    }

    [Fact]
    public async Task A_reseed_that_changes_an_items_source_bumps_its_revision_unrelated_items_stay_put()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        await SeedAsync(database);

        // Simulate the in-repo asset for "alerts" having shipped a new revision since this row was last seeded.
        await using (WidgetTestDbContext db = database.NewContext())
        {
            WidgetGalleryItem alerts = await db.WidgetGalleryItems.SingleAsync(i =>
                i.NaturalKey == "alerts"
            );
            alerts.SourceCode = "<!-- stale, pre-change source -->";
            await db.SaveChangesAsync();
        }

        await SeedAsync(database);

        await using WidgetTestDbContext read = database.NewContext();
        List<WidgetGalleryItem> after = await read.WidgetGalleryItems.ToListAsync();

        after.Single(i => i.NaturalKey == "alerts").SourceRevision.Should().Be(2);
        after.Where(i => i.NaturalKey != "alerts").Should().OnlyContain(i => i.SourceRevision == 1);
    }

    [Fact]
    public async Task Retired_first_party_key_is_soft_deleted_out_of_the_gallery_on_reseed()
    {
        // A widget that was merged/retired (e.g. spotify_player folded into now_playing) must not linger
        // as a pickable gallery item — the hard-cut contract: no deprecated first-party row survives a
        // seed run once its key drops out of the catalogue.
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();

        Guid staleId;
        await using (WidgetTestDbContext db = database.NewContext())
        {
            WidgetGalleryItem stale = new()
            {
                NaturalKey = "a_retired_first_party_widget_key",
                Name = "Retired Widget",
                Framework = "vue",
                SourceKind = "in_repo",
                TrustTier = "first_party",
                ReviewStatus = "verified",
                AvailableInSaaS = true,
                SourceCode = "<script setup></script><template></template>",
            };
            db.WidgetGalleryItems.Add(stale);
            await db.SaveChangesAsync();
            staleId = stale.Id;
        }

        await SeedAsync(database);

        await using WidgetTestDbContext read = database.NewContext();
        WidgetGalleryItem? afterSeed = await read
            .WidgetGalleryItems.IgnoreQueryFilters()
            .SingleOrDefaultAsync(i => i.Id == staleId);

        afterSeed.Should().NotBeNull("the row must still exist — soft-deleted, not hard-deleted");
        afterSeed
            .DeletedAt.Should()
            .NotBeNull("a retired first-party key is pruned from the gallery");
        (await read.WidgetGalleryItems.AnyAsync(i => i.Id == staleId))
            .Should()
            .BeFalse("the default query filter must hide the soft-deleted row from normal reads");
    }

    [Fact]
    public async Task A_legacy_tts_audio_row_is_adopted_in_place_as_the_audio_widget()
    {
        // The Audio Source widget was renamed to Audio (key "audio"). A database that still holds the old
        // "tts_audio" row must end with ONE row: same id, same install count, new key, and the widgets that
        // were installed from it keep pointing at it. A second row would orphan every existing OBS source.
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channelId = Guid.CreateVersion7();
        Guid legacyId;
        Guid widgetId;
        await using (WidgetTestDbContext db = database.NewContext())
        {
            db.Channels.Add(
                new()
                {
                    Id = channelId,
                    OwnerUserId = Guid.CreateVersion7(),
                    TwitchChannelId = "12345",
                    Name = "teststreamer",
                    NameNormalized = "teststreamer",
                    OverlayToken = "tok",
                }
            );
            WidgetGalleryItem legacy = new()
            {
                NaturalKey = "tts_audio",
                Name = "Audio Source",
                Framework = "vue",
                SourceKind = "in_repo",
                TrustTier = "first_party",
                ReviewStatus = "verified",
                AvailableInSaaS = true,
                InstallCount = 4,
                SourceCode = "<script setup></script><template></template>",
            };
            db.WidgetGalleryItems.Add(legacy);
            Widget installed = new()
            {
                Id = Guid.CreateVersion7(),
                BroadcasterId = channelId,
                Name = "Audio Source",
                IsEnabled = true,
                GalleryItemId = legacy.Id,
            };
            db.Widgets.Add(installed);
            await db.SaveChangesAsync();
            legacyId = legacy.Id;
            widgetId = installed.Id;
        }

        await SeedAsync(database);

        await using WidgetTestDbContext read = database.NewContext();
        List<WidgetGalleryItem> audioRows = await read
            .WidgetGalleryItems.IgnoreQueryFilters()
            .Where(i => i.NaturalKey == "audio" || i.NaturalKey == "tts_audio")
            .ToListAsync();

        audioRows.Should().ContainSingle();
        WidgetGalleryItem row = audioRows.Single();
        row.NaturalKey.Should().Be("audio");
        row.Id.Should().Be(legacyId);
        row.Name.Should().Be("Bot Audio");
        row.InstallCount.Should().Be(4);
        row.DeletedAt.Should().BeNull();
        (await read.Widgets.SingleAsync(w => w.Id == widgetId)).GalleryItemId.Should().Be(legacyId);
    }

    [Fact]
    public async Task A_reseed_gives_installed_overlays_the_new_catalogue_text_and_keeps_a_streamers_own_text()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        await SeedAsync(database);
        const string oldText = "A standing display of the current track, far too long to read.";
        Guid channelId = Guid.CreateVersion7();
        Guid untouchedId;
        Guid editedId;
        await using (WidgetTestDbContext db = database.NewContext())
        {
            db.Channels.Add(
                new()
                {
                    Id = channelId,
                    OwnerUserId = Guid.CreateVersion7(),
                    TwitchChannelId = "12345",
                    Name = "teststreamer",
                    NameNormalized = "teststreamer",
                    OverlayToken = "tok",
                }
            );
            WidgetGalleryItem row = await db.WidgetGalleryItems.SingleAsync(i =>
                i.NaturalKey == "now_playing"
            );
            row.Description = oldText;
            Widget untouched = new()
            {
                BroadcasterId = channelId,
                Name = "Now Playing",
                Description = oldText,
                GalleryItemId = row.Id,
            };
            Widget edited = new()
            {
                BroadcasterId = channelId,
                Name = "My song card",
                Description = "My own words.",
                GalleryItemId = row.Id,
            };
            db.Widgets.AddRange(untouched, edited);
            await db.SaveChangesAsync();
            untouchedId = untouched.Id;
            editedId = edited.Id;
        }

        await SeedAsync(database);

        await using WidgetTestDbContext read = database.NewContext();
        string catalogueText = FirstPartyWidgetCatalogue
            .All.Single(w => w.Key == "now_playing")
            .Description;
        (await read.Widgets.SingleAsync(w => w.Id == untouchedId))
            .Description.Should()
            .Be(catalogueText);
        (await read.Widgets.SingleAsync(w => w.Id == editedId))
            .Description.Should()
            .Be("My own words.");
    }

    [Fact]
    public async Task Gift_alerts_bind_the_canonical_gift_event_name_never_gift_sub()
    {
        // The GiftSubscriptionBroadcastHandler emits "gift" — the name the alerts/goal_bar/labels/event_ticker
        // SFCs bind. A "gift_sub" appearing anywhere in the seeded catalogue (subscriptions OR SFC source) would
        // silently disconnect gift alerts from every seeded widget.
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();

        await SeedAsync(database);

        await using WidgetTestDbContext db = database.NewContext();
        List<WidgetGalleryItem> items = await db.WidgetGalleryItems.ToListAsync();

        items.Should().OnlyContain(i => !i.DefaultEventSubscriptions.Contains("gift_sub"));
        items.Should().OnlyContain(i => i.SourceCode == null || !i.SourceCode.Contains("gift_sub"));
        items
            .Where(i => i.NaturalKey is "alerts" or "goal_bar" or "labels" or "event_ticker")
            .Should()
            .HaveCount(4)
            .And.OnlyContain(i => i.DefaultEventSubscriptions.Contains("gift"));
    }

    [Fact]
    public void Orders_with_global_reference_data()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        using WidgetTestDbContext db = database.NewContext();

        new FirstPartyWidgetCatalogueSeeder(db).Order.Should().Be(10);
    }
}
