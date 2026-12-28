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

using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Identity.Entities;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Proves the typed settings schema is complete and correctly wired: every first-party widget type has a schema
/// whose fields cover exactly its <c>DefaultSettings</c> keys (the drift guard — a new or renamed settings key with
/// no matching field fails the build), each field's default is the catalogue default, and a select/multiselect
/// field carries usable options. Also proves the service resolves a first-party widget's schema from its gallery
/// link and refuses a self-authored custom widget.
/// </summary>
public sealed class WidgetSettingsSchemaTests
{
    private static readonly WidgetSettingsSchemaProvider Provider = new();

    // The control types the schema is allowed to emit (must match the frontend field renderer's known set).
    private static readonly HashSet<string> KnownFieldTypes =
    [
        "bool",
        "number",
        "text",
        "color",
        "select",
        "multiselect",
        "json",
        "time",
        "date",
        "datetime",
        "timezone",
        "duration",
    ];

    [Theory]
    [InlineData("audio")]
    [InlineData("tts_audio")]
    public void The_audio_schema_resolves_under_its_new_key_and_its_old_key(string key)
    {
        WidgetSettingsSchema? schema = Provider.GetByKey(key);

        schema.Should().NotBeNull();
        schema.WidgetKey.Should().Be("audio");
        schema.Fields.Select(f => f.Key).Should().BeEquivalentTo("showIndicator", "accentColor");
    }

    [Fact]
    public void The_music_player_schema_has_a_bounded_volume_and_a_mute_switch()
    {
        WidgetSettingsSchema? schema = Provider.GetByKey("music_player");

        schema.Should().NotBeNull();
        schema
            .Fields.Select(f => f.Key)
            .Should()
            .BeEquivalentTo("volume", "muted", "showIndicator", "enableAudio", "accentColor");
        WidgetSettingsField volume = schema.Fields.Single(f => f.Key == "volume");
        volume.Type.Should().Be("number");
        volume.Min.Should().Be(0);
        volume.Max.Should().Be(100);
        schema.Fields.Single(f => f.Key == "muted").Type.Should().Be("bool");
    }

    [Fact]
    public void Every_widget_that_draws_offers_the_three_themes_and_a_sound_only_widget_offers_none()
    {
        // The emote wall draws only the emotes themselves: no card, no type, no color (Stoney, 2026-11-25).
        // Media Pop draws only the streamer's own picture or clip, so a theme would change nothing there either.
        string[] noLook = ["audio", "music_player", "emote_wall", "media_pop"];

        foreach (WidgetSettingsSchema schema in Provider.GetAll())
        {
            WidgetSettingsField? theme = schema.Fields.SingleOrDefault(f =>
                f.Key == FirstPartyWidgetCatalogue.ThemeSettingKey
            );

            if (noLook.Contains(schema.WidgetKey))
            {
                theme
                    .Should()
                    .BeNull($"'{schema.WidgetKey}' has no themed parts, so it has no look to pick");
                continue;
            }

            theme
                .Should()
                .NotBeNull($"'{schema.WidgetKey}' draws, so the streamer picks its theme");
            theme.Type.Should().Be("select");
            theme.Default.Should().Be("sticker");
            theme
                .Options!.Select(o => o.Value)
                .Should()
                .Equal("sticker", "ink", "print", "classic");
            theme.Label.Key.Should().Be("widget.shared.theme.label");
            schema
                .Fields[0]
                .Key.Should()
                .Be(
                    FirstPartyWidgetCatalogue.ThemeSettingKey,
                    $"'{schema.WidgetKey}' shows its theme first, not under the other fields"
                );
        }
    }

    // Stoney, 2026-12-13: "why does it have theme settings that do nothing". A look changes a widget only through
    // the theme's variables or its classes, so a widget that uses neither must not offer the choice.
    [Fact]
    public void A_widget_that_offers_a_theme_draws_with_the_theme()
    {
        string[] themeClasses =
        [
            .. Regex
                .Matches(ThemeStyleSheet(), @"\.(nnz-[a-z0-9-]+)")
                .Select(match => match.Groups[1].Value)
                .Where(name => name != "nnz-widget")
                .Distinct(),
        ];

        List<string> themeChangesNothing =
        [
            .. Provider
                .GetAll()
                .Where(schema =>
                    schema.Fields.Any(f => f.Key == FirstPartyWidgetCatalogue.ThemeSettingKey)
                )
                .Select(schema => schema.WidgetKey)
                .Where(key =>
                {
                    string source = FirstPartyWidgetSettings.SourceOf(key);
                    string template = source[
                        source.IndexOf("<template>", StringComparison.Ordinal)..
                    ];
                    return !source.Contains("var(--nnz-", StringComparison.Ordinal)
                        && !themeClasses.Any(name =>
                            Regex.IsMatch(template, $@"\b{name}(?![a-z0-9-])")
                        );
                }),
        ];

        themeChangesNothing.Should().BeEmpty();
    }

    private static string ThemeStyleSheet()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "server", "src")))
            dir = dir.Parent;

        dir.Should().NotBeNull("the test reads the theme from the repository");
        return File.ReadAllText(
            Path.Combine(
                dir.FullName,
                "server",
                "src",
                "NomNomzBot.Infrastructure",
                "Content",
                "Widgets",
                "Theme",
                "overlay-theme.css"
            )
        );
    }

    [Fact]
    public void The_emote_wall_offers_no_color_and_six_flights()
    {
        WidgetSettingsSchema schema = Provider.GetByKey("emote_wall")!;

        schema
            .Fields.Select(f => f.Key)
            .Should()
            .Equal("anchor", "density", "maxHeight", "size", "animation", "providers");
        schema
            .Fields.Single(f => f.Key == "animation")
            .Options!.Select(o => o.Value)
            .Should()
            .Equal("float", "rain", "pop", "burst", "bounce", "wave");
    }

    [Fact]
    public void The_chat_box_has_only_the_shared_theme_setting()
    {
        WidgetSettingsField style = Provider
            .GetByKey("chat_box")!
            .Fields.Single(f => f.Key == "overlayTheme");

        style.Options!.Select(o => o.Value).Should().Equal("sticker", "ink", "print", "classic");
        Provider.GetByKey("chat_box")!.Fields.Should().NotContain(f => f.Key == "theme");
    }

    [Fact]
    public void The_chat_box_avatar_is_an_on_by_default_bool_the_catalogue_also_defaults_on()
    {
        WidgetSettingsField field = Provider
            .GetByKey("chat_box")!
            .Fields.Single(f => f.Key == "showAvatar");

        field.Type.Should().Be("bool");
        field.Default.Should().Be(true);
        field.Label.Key.Should().Be("widget.chat_box.showAvatar.label");
        FirstPartyWidgetCatalogue
            .All.Single(w => w.Key == "chat_box")
            .DefaultSettings["showAvatar"]
            .Should()
            .Be(true);
    }

    [Fact]
    public void The_chat_box_role_badge_is_an_off_by_default_bool()
    {
        WidgetSettingsField field = Provider
            .GetByKey("chat_box")!
            .Fields.Single(f => f.Key == "showRoleBadge");

        field.Type.Should().Be("bool");
        field.Default.Should().Be(false);
        field.Label.Key.Should().Be("widget.chat_box.showRoleBadge.label");
    }

    [Fact]
    public void Every_first_party_widget_type_has_a_schema()
    {
        HashSet<string> schematised = [.. Provider.GetAll().Select(s => s.WidgetKey)];
        HashSet<string> catalogue = [.. FirstPartyWidgetCatalogue.All.Select(w => w.Key)];

        schematised
            .Should()
            .BeEquivalentTo(
                catalogue,
                "every first-party widget must have exactly one settings schema (no type left un-schematised, "
                    + "no orphan schema)"
            );
    }

    [Fact]
    public void Each_schema_covers_exactly_its_default_settings_keys_wired_to_the_catalogue_defaults()
    {
        foreach (FirstPartyWidgetDefinition definition in FirstPartyWidgetCatalogue.All)
        {
            WidgetSettingsSchema? schema = Provider.GetByKey(definition.Key);
            schema.Should().NotBeNull($"'{definition.Key}' must have a schema");

            // The set of field keys must equal the set of settings keys the widget honours — no key unconfigurable,
            // no field for a key the widget does not read.
            HashSet<string> fieldKeys = [.. schema.Fields.Select(f => f.Key)];
            fieldKeys
                .Should()
                .BeEquivalentTo(
                    definition.DefaultSettings.Keys,
                    $"'{definition.Key}' fields must cover exactly its DefaultSettings keys"
                );

            // No duplicate fields for the same key.
            schema
                .Fields.Select(f => f.Key)
                .Should()
                .OnlyHaveUniqueItems($"'{definition.Key}' must not declare a key twice");

            // The read-only event-subscription reference is the widget's real default topic set.
            schema
                .EventSubscriptions.Should()
                .Equal(
                    definition.DefaultEventSubscriptions,
                    $"'{definition.Key}' event subscriptions"
                );

            foreach (WidgetSettingsField field in schema.Fields)
            {
                KnownFieldTypes
                    .Should()
                    .Contain(
                        field.Type,
                        $"'{definition.Key}.{field.Key}' uses a renderable control type"
                    );

                field
                    .Label.Key.Should()
                    .NotBeNullOrWhiteSpace($"'{definition.Key}.{field.Key}' needs a label key");
                field
                    .Group.Key.Should()
                    .NotBeNullOrWhiteSpace($"'{definition.Key}.{field.Key}' needs a group key");

                // The default shown in the form IS the catalogue default (same instance) — proves defaults are read
                // back from the seeded catalogue, never re-typed (which is how they would silently drift).
                field
                    .Default.Should()
                    .BeSameAs(
                        definition.DefaultSettings[field.Key],
                        $"'{definition.Key}.{field.Key}' default must come from the catalogue"
                    );
            }
        }
    }

    [Fact]
    public void Choice_fields_carry_usable_options_and_a_valid_default()
    {
        foreach (WidgetSettingsSchema schema in Provider.GetAll())
        {
            foreach (
                WidgetSettingsField field in schema.Fields.Where(f =>
                    f.Type is "select" or "multiselect"
                )
            )
            {
                field
                    .Options.Should()
                    .NotBeNullOrEmpty(
                        $"'{schema.WidgetKey}.{field.Key}' is a choice field and needs options"
                    );
                field
                    .Options!.Select(o => o.Value)
                    .Should()
                    .OnlyHaveUniqueItems(
                        $"'{schema.WidgetKey}.{field.Key}' options must be distinct"
                    );
                field
                    .Options!.Should()
                    .OnlyContain(
                        o =>
                            !string.IsNullOrWhiteSpace(o.Value)
                            && !string.IsNullOrWhiteSpace(o.Label.Key),
                        $"'{schema.WidgetKey}.{field.Key}' every option needs a value + label key"
                    );

                // A single-choice field's default value must be one of the offered options.
                if (field is { Type: "select", Default: string defaultValue })
                    field
                        .Options!.Select(o => o.Value)
                        .Should()
                        .Contain(
                            defaultValue,
                            $"'{schema.WidgetKey}.{field.Key}' default is a valid option"
                        );
            }
        }
    }

    [Fact]
    public async Task Service_resolves_a_first_party_widgets_schema_from_its_gallery_link()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid galleryItemId = Guid.CreateVersion7();
        Guid widgetId = Guid.CreateVersion7();

        await using (WidgetTestDbContext db = database.NewContext())
        {
            db.Channels.Add(NewChannel(channel));
            db.WidgetGalleryItems.Add(
                new()
                {
                    Id = galleryItemId,
                    NaturalKey = "chat_box",
                    Name = "Chat Box",
                    Framework = "vue",
                    TrustTier = "first_party",
                    SourceKind = "in_repo",
                    ReviewStatus = "verified",
                    SourceCode = "<template/>",
                }
            );
            db.Widgets.Add(
                new()
                {
                    Id = widgetId,
                    BroadcasterId = channel,
                    Name = "Chat Box",
                    Framework = "vue",
                    Source = "first_party",
                    GalleryItemId = galleryItemId,
                    IsEnabled = true,
                }
            );
            await db.SaveChangesAsync();
        }

        await using (WidgetTestDbContext db = database.NewContext())
        {
            Result<WidgetSettingsSchema> result = await NewService(db)
                .GetSettingsSchemaAsync(channel.ToString(), widgetId.ToString());

            result.IsSuccess.Should().BeTrue(result.ErrorMessage);
            result.Value.WidgetKey.Should().Be("chat_box");
            result
                .Value.Fields.Select(f => f.Key)
                .Should()
                .Contain(["overlayTheme", "fontSize", "showTimestamps", "accentColor"]);
            result.Value.Fields.Single(f => f.Key == "overlayTheme").Type.Should().Be("select");
            result.Value.Fields.Single(f => f.Key == "accentColor").Type.Should().Be("color");
        }
    }

    [Fact]
    public async Task Service_refuses_a_schema_for_a_self_authored_custom_widget()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = Guid.CreateVersion7();
        Guid widgetId = Guid.CreateVersion7();

        await using (WidgetTestDbContext db = database.NewContext())
        {
            db.Channels.Add(NewChannel(channel));
            db.Widgets.Add(
                new()
                {
                    Id = widgetId,
                    BroadcasterId = channel,
                    Name = "My custom overlay",
                    Framework = "vue",
                    Source = "custom",
                    GalleryItemId = null,
                    IsEnabled = true,
                }
            );
            await db.SaveChangesAsync();
        }

        await using (WidgetTestDbContext db = database.NewContext())
        {
            Result<WidgetSettingsSchema> result = await NewService(db)
                .GetSettingsSchemaAsync(channel.ToString(), widgetId.ToString());

            result.IsFailure.Should().BeTrue();
            result.ErrorCode.Should().Be("WIDGET_NO_SETTINGS_SCHEMA");
        }
    }

    // A widget row has an FK to its channel (BroadcasterId → Channel), enforced by the real SQLite schema, so the
    // channel must exist before the widget is inserted — even though schema resolution never reads the channel.
    private static Channel NewChannel(Guid channelId) =>
        new()
        {
            Id = channelId,
            OwnerUserId = Guid.CreateVersion7(),
            TwitchChannelId = "12345",
            Name = "teststreamer",
            NameNormalized = "teststreamer",
            OverlayToken = "tok",
        };

    private static WidgetService NewService(WidgetTestDbContext db) =>
        new(
            db,
            new ConfigurationBuilder().Build(),
            Substitute.For<IEventBus>(),
            Substitute.For<IWidgetBuildService>(),
            new WidgetSettingsSchemaProvider(),
            new FakeTimeProvider(new(2026, 6, 20, 12, 0, 0, TimeSpan.Zero)),
            Substitute.For<IMusicService>(),
            Substitute.For<IScriptStorageService>(),
            new PipelineStepReferenceScanner(db),
            Substitute.For<IOverlayPresenceRegistry>(),
            Substitute.For<NomNomzBot.Domain.Music.Interfaces.IPlaybackStateReader>()
        );
}
