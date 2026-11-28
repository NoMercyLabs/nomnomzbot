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

using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// The page zoom is switched off by the widget VERSION that declares itself fixed (the marker in its own files),
/// never by the gallery key: an installed widget still on its old bundle keeps the zoom that bundle relies on, a
/// new version turns it off, and pointing the widget back to the old version restores the zoom.
/// </summary>
public sealed class WidgetServiceFixedOverlayTests
{
    private static readonly Guid ChannelId = Guid.CreateVersion7();
    private static readonly Guid WidgetId = Guid.CreateVersion7();
    private static readonly Guid OldVersion = Guid.CreateVersion7();
    private static readonly Guid FixedVersion = Guid.CreateVersion7();

    private const string OldSource = "<template><div class=\"nnz-zoomed\"></div></template>";
    private static readonly string FixedSource =
        $"<!-- {FirstPartyWidgetCatalogue.FixedOverlayMarker}: pinned -->\n<template><div></div></template>";

    private static async Task<Dictionary<string, object>> EffectiveAsync(
        WidgetSqliteTestDatabase database
    )
    {
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = new(
            db,
            new ConfigurationBuilder().Build(),
            Substitute.For<IEventBus>(),
            Substitute.For<IWidgetBuildService>(),
            new WidgetSettingsSchemaProvider(),
            new FakeTimeProvider(),
            Substitute.For<IMusicService>(),
            Substitute.For<IScriptStorageService>(),
            new PipelineStepReferenceScanner(db),
            Substitute.For<IOverlayPresenceRegistry>(),
            Substitute.For<IPlaybackStateReader>()
        );

        Result<Dictionary<string, object>> result = await service.GetEffectiveSettingsAsync(
            ChannelId,
            WidgetId
        );
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        return result.Value;
    }

    private static async Task<WidgetSqliteTestDatabase> SeedAsync(Guid active)
    {
        WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        await using WidgetTestDbContext db = database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = ChannelId,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "12345",
                Name = "teststreamer",
                NameNormalized = "teststreamer",
                OverlayToken = "tok",
            }
        );
        foreach (
            (Guid id, int number, string source) in new[]
            {
                (OldVersion, 1, OldSource),
                (FixedVersion, 2, FixedSource),
            }
        )
            db.WidgetVersions.Add(
                new()
                {
                    Id = id,
                    WidgetId = WidgetId,
                    BroadcasterId = ChannelId,
                    VersionNumber = number,
                    SourceCode = source,
                    FilesJson = ProjectJson.SerializeFiles(
                        new Dictionary<string, string> { ["App.vue"] = source }
                    ),
                    BuildStatus = "success",
                    ContentHash = "hash" + number,
                }
            );
        db.Widgets.Add(
            new()
            {
                Id = WidgetId,
                BroadcasterId = ChannelId,
                Name = "Chat Box",
                Framework = "vue",
                Source = "custom",
                IsEnabled = true,
                Settings = new(),
                ActiveVersionId = active,
                EventSubscriptions = [],
            }
        );
        await db.SaveChangesAsync();
        return database;
    }

    [Fact]
    public async Task A_version_that_declares_itself_fixed_turns_the_page_zoom_off()
    {
        using WidgetSqliteTestDatabase database = await SeedAsync(FixedVersion);

        (await EffectiveAsync(database))
            .Should()
            .Contain(FirstPartyWidgetCatalogue.PageFitSettingKey, false);
    }

    [Fact]
    public async Task An_old_version_without_the_marker_keeps_the_page_zoom()
    {
        using WidgetSqliteTestDatabase database = await SeedAsync(OldVersion);

        (await EffectiveAsync(database))
            .Should()
            .NotContainKey(FirstPartyWidgetCatalogue.PageFitSettingKey);
    }

    [Fact]
    public async Task Pointing_the_widget_back_to_the_old_version_restores_the_page_zoom()
    {
        using WidgetSqliteTestDatabase database = await SeedAsync(FixedVersion);
        (await EffectiveAsync(database))
            .Should()
            .ContainKey(FirstPartyWidgetCatalogue.PageFitSettingKey);

        await using (WidgetTestDbContext db = database.NewContext())
        {
            db.Widgets.Single(w => w.Id == WidgetId).ActiveVersionId = OldVersion;
            await db.SaveChangesAsync();
        }

        (await EffectiveAsync(database))
            .Should()
            .NotContainKey(FirstPartyWidgetCatalogue.PageFitSettingKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"App.vue\":\"nothing here\"}")]
    public void No_files_or_files_without_the_marker_do_not_declare_a_fixed_overlay(
        string? filesJson
    ) => WidgetService.DeclaresFixedOverlay(filesJson).Should().BeFalse();

    [Fact]
    public void Only_the_fixed_first_party_source_carries_the_marker()
    {
        Assembly assembly = typeof(FirstPartyWidgetCatalogue).Assembly;
        List<string> marked = [];
        foreach (FirstPartyWidgetDefinition widget in FirstPartyWidgetCatalogue.All)
        {
            using System.IO.Stream? stream = assembly.GetManifestResourceStream(
                $"NomNomzBot.Infrastructure.Content.Widgets.Assets.{widget.Key}.vue"
            );
            using StreamReader reader = new(stream!);
            if (reader.ReadToEnd().Contains(FirstPartyWidgetCatalogue.FixedOverlayMarker))
                marked.Add(widget.Key);
        }

        marked.Should().Equal("chat_box");
    }

    [Fact]
    public async Task The_seeded_gallery_hands_installs_and_updates_the_fixed_chat_box_source()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        await using (WidgetTestDbContext db = database.NewContext())
        {
            await new FirstPartyWidgetCatalogueSeeder(db).SeedAsync();
            await db.SaveChangesAsync();
        }

        // A gallery row still holding the old source (a deploy before the fix) is refreshed in place by the
        // next seed; the revision moves, so installed widgets read as "update available" and an update
        // compiles the fixed source. Nothing but the gallery row is touched.
        await using (WidgetTestDbContext db = database.NewContext())
        {
            WidgetGalleryItem row = db.WidgetGalleryItems.Single(i => i.NaturalKey == "chat_box");
            row.SourceCode = OldSource;
            await db.SaveChangesAsync();
        }
        await using (WidgetTestDbContext db = database.NewContext())
        {
            await new FirstPartyWidgetCatalogueSeeder(db).SeedAsync();
            await db.SaveChangesAsync();
        }

        await using WidgetTestDbContext read = database.NewContext();
        WidgetGalleryItem chatBox = read.WidgetGalleryItems.Single(i => i.NaturalKey == "chat_box");
        chatBox.SourceCode.Should().Contain(FirstPartyWidgetCatalogue.FixedOverlayMarker);
        chatBox.SourceRevision.Should().BeGreaterThan(1);
        WidgetService
            .DeclaresFixedOverlay(
                ProjectJson.SerializeFiles(
                    new Dictionary<string, string> { ["App.vue"] = chatBox.SourceCode! }
                )
            )
            .Should()
            .BeTrue();
    }
}
