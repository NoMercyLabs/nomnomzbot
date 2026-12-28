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

using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.Pipeline;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NomNomzBot.Infrastructure.Widgets.Pipeline;
using NomNomzBot.Infrastructure.Widgets.PipelineActions;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// A self-authored widget declares its settings in <c>settings.json</c>: the saved project's file feeds the
/// settings schema, an absent file keeps the no-schema answer, and an invalid file rejects the save before a
/// version is stored.
/// </summary>
public sealed class WidgetServiceCustomSettingsTests : IClassFixture<VueSfcCompilerFixture>
{
    private const string Html = "<div id=\"w\">hi</div>";

    private const string Declaration = """
        { "fields": [
          { "key": "accent", "label": "Accent colour", "type": "color", "default": "#ff0066" },
          { "key": "title", "label": "Title", "type": "text", "default": "Hello" }
        ] }
        """;

    private static readonly FakeTimeProvider Clock = new(new(2026, 7, 16, 12, 0, 0, TimeSpan.Zero));

    private readonly VueSfcCompilerFixture _fixture;

    public WidgetServiceCustomSettingsTests(VueSfcCompilerFixture fixture) => _fixture = fixture;

    private WidgetService NewService(WidgetTestDbContext db) =>
        new(
            db,
            new ConfigurationBuilder().Build(),
            Substitute.For<IEventBus>(),
            new EsbuildWidgetBuildService(
                new ProcessRunner(),
                _fixture.Compiler,
                new WidgetDependencyAllowlist(),
                new ConfigurationBuilder().AddEnvironmentVariables().Build(),
                NullLogger<EsbuildWidgetBuildService>.Instance
            ),
            new WidgetSettingsSchemaProvider(),
            Clock,
            Substitute.For<IMusicService>(),
            Substitute.For<IScriptStorageService>(),
            new PipelineStepReferenceScanner(db),
            Substitute.For<IOverlayPresenceRegistry>(),
            Substitute.For<IPlaybackStateReader>()
        );

    private static async Task<(Guid Channel, Guid Widget)> SeedAsync(
        WidgetSqliteTestDatabase database
    )
    {
        Guid channelId = Guid.CreateVersion7();
        Guid widgetId = Guid.CreateVersion7();
        await using WidgetTestDbContext db = database.NewContext();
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
        db.Widgets.Add(
            new()
            {
                Id = widgetId,
                BroadcasterId = channelId,
                Name = "My widget",
                Framework = "vanilla",
                Source = "custom",
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        return (channelId, widgetId);
    }

    private static ProjectDto Project(string? settingsJson)
    {
        Dictionary<string, string> files = new() { ["index.html"] = Html };
        if (settingsJson is not null)
            files["settings.json"] = settingsJson;
        return new(files, new("index.html", "widget", "vanilla", []));
    }

    [Theory]
    [InlineData("accent", "#00ff00", "#00ff00")]
    [InlineData("accent", "greenish", "#111111")]
    [InlineData("unknown", "#00ff00", "#111111")]
    public async Task SetWidgetSetting_ChangesOnlyThatSetting_AndOnlyToAValueThatFits(
        string setting,
        string value,
        string accentAfter
    )
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        await service.SaveProjectAsync(channel.ToString(), widget.ToString(), Project(Declaration));
        await service.UpdateAsync(
            channel.ToString(),
            widget.ToString(),
            new()
            {
                Settings = new() { ["accent"] = "#111111", ["title"] = "Welcome" },
            }
        );
        SetWidgetSettingAction step = new(Substitute.For<IChannelRegistry>(), service);

        ActionResult result = await step.ExecuteAsync(
            new()
            {
                BroadcasterId = channel,
                TriggeredByUserId = "u1",
                TriggeredByDisplayName = "Viewer",
                MessageId = "msg-1",
                RawMessage = "!color",
            },
            new()
            {
                Type = "set_widget_setting",
                Parameters = new Dictionary<string, JsonElement>
                {
                    ["widget_id"] = JsonSerializer.SerializeToElement(widget.ToString()),
                    ["setting"] = JsonSerializer.SerializeToElement(setting),
                    ["value"] = JsonSerializer.SerializeToElement(value),
                },
            }
        );

        result.Succeeded.Should().Be(accentAfter == value, result.ErrorMessage);
        await using WidgetTestDbContext fresh = database.NewContext();
        Widget stored = await fresh.Widgets.SingleAsync(saved => saved.Id == widget);
        stored.Settings["accent"].ToString().Should().Be(accentAfter);
        stored.Settings["title"].ToString().Should().Be("Welcome");
    }

    [Theory]
    [InlineData("nl", "Lettergrootte")]
    [InlineData("en", "Font size")]
    [InlineData("de", "Font size")]
    [InlineData(null, "Font size")]
    public async Task SettingPicker_NamesAShippedSettingInTheReadersLanguage(
        string? language,
        string name
    )
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        Guid galleryItem = Guid.CreateVersion7();
        db.WidgetGalleryItems.Add(
            new()
            {
                Id = galleryItem,
                Name = "Chat box",
                Framework = "vue",
                TrustTier = "first_party",
                SourceKind = "in_repo",
                NaturalKey = "chat_box",
                SourceCode = "SOURCE_V1",
                SourceRevision = 1,
                ReviewStatus = "verified",
                AvailableInSaaS = true,
                DefaultEventSubscriptions = [],
                DefaultSettings = new(),
            }
        );
        (await db.Widgets.SingleAsync(saved => saved.Id == widget)).GalleryItemId = galleryItem;
        await db.SaveChangesAsync();
        WidgetSettingOptionProvider picker = new(NewService(db));

        Result<PipelineOptionListResult> options = await picker.GetOptionsAsync(
            channel,
            new(
                null,
                "fontSize",
                new(),
                new Dictionary<string, string> { ["widget_id"] = widget.ToString() },
                language
            )
        );

        options.IsSuccess.Should().BeTrue(options.ErrorMessage);
        options.Value.Items.Select(option => option.Label).Should().Equal(name);
    }

    [Fact]
    public async Task GetSettingsSchema_CustomWidgetWithSettingsJson_ReturnsItsDeclaredFields()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        Result<WidgetVersionDetail> saved = await service.SaveProjectAsync(
            channel.ToString(),
            widget.ToString(),
            Project(Declaration)
        );
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);

        Result<WidgetSettingsSchema> schema = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );

        schema.IsSuccess.Should().BeTrue(schema.ErrorMessage);
        schema.Value.WidgetKey.Should().Be("custom");
        schema.Value.Name.Should().Be("My widget");
        schema
            .Value.Fields.Select(f => (f.Key, f.Type, f.Default, f.Label.Text))
            .Should()
            .Equal(
                ("accent", "color", "#ff0066", "Accent colour"),
                ("title", "text", "Hello", "Title")
            );
    }

    // Owner, 2026-11-26: "the bot ui should now react to config objects from code right?" A system widget whose
    // code declares settings shows them: a declared key replaces the catalogue field, a new key is added.
    [Fact]
    public async Task GetSettingsSchema_SystemWidgetWithDeclaredSettings_MergesThemAndTheCodeWins()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using (WidgetTestDbContext seed = database.NewContext())
        {
            WidgetGalleryItem item = new() { Name = "Event Ticker", NaturalKey = "event_ticker" };
            seed.WidgetGalleryItems.Add(item);
            (await seed.Widgets.FirstAsync(w => w.Id == widget)).GalleryItemId = item.Id;
            await seed.SaveChangesAsync();
        }

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        (
            await service.SaveProjectAsync(
                channel.ToString(),
                widget.ToString(),
                Project(
                    """
                    { "fields": [
                      { "key": "width", "label": "Band width", "type": "number", "default": 640 },
                      { "key": "glow", "label": "Glow", "type": "bool", "default": true }
                    ] }
                    """
                )
            )
        ).IsSuccess.Should().BeTrue();

        Result<WidgetSettingsSchema> schema = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );

        schema.IsSuccess.Should().BeTrue(schema.ErrorMessage);
        schema.Value.WidgetKey.Should().Be("event_ticker");
        List<string> keys = [.. schema.Value.Fields.Select(f => f.Key)];
        keys.Should().Contain(["anchor", "fullWidth", "width", "glow"]);
        keys.Should().OnlyHaveUniqueItems();
        WidgetSettingsField width = schema.Value.Fields.Single(f => f.Key == "width");
        (width.Label.Text, width.Default).Should().Be(("Band width", 640.0));
        keys.IndexOf("glow")
            .Should()
            .Be(keys.Count - 1, "a new key goes after the catalogue fields");
    }

    // Owner, 2026-12-08: "i removed the accent color from the config but it is still in the sidebar".
    [Theory]
    [InlineData("{ showIndicator: field.toggle(false, { section: 'content' }) }", "showIndicator")]
    [InlineData("{ glow: true }", "glow")]
    [InlineData("{}")]
    public async Task ASettingRemovedFromTheCodeOfASystemWidget_IsGoneFromTheFormAndTheOverlay(
        string settings,
        params string[] expected
    )
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using (WidgetTestDbContext seed = database.NewContext())
        {
            WidgetGalleryItem item = new() { Name = "Bot Audio", NaturalKey = "audio" };
            seed.WidgetGalleryItems.Add(item);
            Widget row = await seed.Widgets.FirstAsync(w => w.Id == widget);
            row.GalleryItemId = item.Id;
            row.Settings = new() { ["accentColor"] = "#E00047", ["enableAudio"] = true };
            await seed.SaveChangesAsync();
        }

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        Dictionary<string, string> files = new()
        {
            ["index.html"] = $"{Html}<script>NomNomz.defineSettings({settings});</script>",
        };
        Result<WidgetVersionDetail> saved = await service.SaveProjectAsync(
            channel.ToString(),
            widget.ToString(),
            new(files, new("index.html", "widget", "vanilla", []))
        );
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);

        Result<WidgetSettingsSchema> schema = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );
        Result<Dictionary<string, object>> overlay = await service.GetEffectiveSettingsAsync(
            channel,
            widget
        );

        schema.Value.Fields.Select(f => f.Key).Should().Equal(expected);
        overlay.Value.Should().NotContainKey("accentColor").And.ContainKey("enableAudio");
    }

    [Fact]
    public async Task GetSettingsSchema_CustomWidgetWithoutSettingsJson_KeepsNoSchemaCode()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        (await service.SaveProjectAsync(channel.ToString(), widget.ToString(), Project(null)))
            .IsSuccess.Should()
            .BeTrue();

        Result<WidgetSettingsSchema> schema = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );

        schema.IsFailure.Should().BeTrue();
        schema.ErrorCode.Should().Be("WIDGET_NO_SETTINGS_SCHEMA");
    }

    [Fact]
    public async Task SaveProject_InvalidSettingsJson_FailsAndStoresNoNewVersion()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);

        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        (
            await service.SaveProjectAsync(
                channel.ToString(),
                widget.ToString(),
                Project(Declaration)
            )
        )
            .IsSuccess.Should()
            .BeTrue();

        Result<WidgetVersionDetail> bad = await service.SaveProjectAsync(
            channel.ToString(),
            widget.ToString(),
            Project(
                "{ \"fields\": [ { \"key\": \"a\", \"label\": \"A\", \"type\": \"slider\", \"default\": 1 } ] }"
            )
        );

        bad.IsFailure.Should().BeTrue();
        bad.ErrorCode.Should().Be("WIDGET_SETTINGS_INVALID");
        bad.ErrorMessage.Should().Contain("\"a\"");
        (await db.WidgetVersions.CountAsync(v => v.WidgetId == widget)).Should().Be(1);
    }
}
