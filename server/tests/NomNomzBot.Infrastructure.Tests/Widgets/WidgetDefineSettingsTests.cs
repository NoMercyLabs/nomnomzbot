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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Events;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// A self-authored widget declares its settings form from its own code with <c>NomNomz.defineSettings({...})</c>: the
/// build reads the object literal from the source (the server never runs overlay code), the schema read serves
/// those fields, a literal that is not static fails the build with its line, and settings.json keeps working.
/// </summary>
public sealed class WidgetDefineSettingsTests : IClassFixture<VueSfcCompilerFixture>
{
    private const string Declared = """
        <div id="w"></div>
        <script>
          const settings = NomNomz.defineSettings({
            // The form the dashboard shows.
            fields: [
              { key: 'fontSize', label: 'Font size', type: 'number', default: 24, },
              { key: "accent", label: 'Streamer\'s accent', type: "color", default: '#ff0066' },
              { key: 'mode', label: 'Mode', type: 'select', default: 'dark',
                options: [ { value: 'dark', label: 'Dark' }, { value: 'light', label: 'Light' } ] },
            ],
          });
        </script>
        """;

    private const string SettingsJson = """
        { "fields": [ { "key": "title", "label": "Title", "type": "text", "default": "Hello" } ] }
        """;

    private static readonly FakeTimeProvider Clock = new(new(2026, 7, 16, 12, 0, 0, TimeSpan.Zero));

    private readonly VueSfcCompilerFixture _fixture;

    public WidgetDefineSettingsTests(VueSfcCompilerFixture fixture) => _fixture = fixture;

    private EsbuildWidgetBuildService NewBuildService() =>
        new(
            new ProcessRunner(),
            _fixture.Compiler,
            new WidgetDependencyAllowlist(),
            new ConfigurationBuilder().AddEnvironmentVariables().Build(),
            NullLogger<EsbuildWidgetBuildService>.Instance
        );

    [Fact]
    public async Task SaveProject_DefineCanvas_GivesObsAndTheListThatSize()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        IEventBus events = Substitute.For<IEventBus>();
        WidgetService service = NewService(db, events);

        Result<WidgetVersionDetail> saved = await service.SaveProjectAsync(
            channel.ToString(),
            widget.ToString(),
            Project("<script>nnz.defineCanvas({ width: 800, height: 300 });</script>")
        );

        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
        await events
            .Received(1)
            .PublishAsync(
                Arg.Is<WidgetSettingsChangedEvent>(e =>
                    e.WidgetId == widget
                    && Equals(e.Settings["designWidth"], 800)
                    && Equals(e.Settings["designHeight"], 300)
                ),
                Arg.Any<CancellationToken>()
            );
        ObsBrowserSource size = new(800, 300, false, false);
        (await service.GetAsync(channel.ToString(), widget.ToString()))
            .Value.ObsSetup.Should()
            .Be(size);
        (await service.ListAsync(channel.ToString(), new()))
            .Value.Items.Single()
            .ObsSetup.Should()
            .Be(size);
    }

    [Fact]
    public async Task SaveProject_DefineCanvasWithAVariable_StoresNoVersion()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();

        Result<WidgetVersionDetail> saved = await NewService(db)
            .SaveProjectAsync(
                channel.ToString(),
                widget.ToString(),
                Project("<script>nnz.defineCanvas({ width: size, height: 300 });</script>")
            );

        saved.ErrorCode.Should().Be(WidgetCanvasDeclaration.InvalidCode);
        db.WidgetVersions.Count(v => v.WidgetId == widget).Should().Be(0);
    }

    private WidgetService NewService(WidgetTestDbContext db, IEventBus? events = null) =>
        new(
            db,
            new ConfigurationBuilder().Build(),
            events ?? Substitute.For<IEventBus>(),
            NewBuildService(),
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

    private static ProjectDto Project(string html, string? settingsJson = null)
    {
        Dictionary<string, string> files = new() { ["index.html"] = html };
        if (settingsJson is not null)
            files["settings.json"] = settingsJson;
        return new(files, new("index.html", "widget", "vanilla", []));
    }

    [Fact]
    public async Task GetSettingsSchema_SourceCallsDefineSettings_ReturnsExactlyThoseFields()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        (await service.SaveProjectAsync(channel.ToString(), widget.ToString(), Project(Declared)))
            .IsSuccess.Should()
            .BeTrue();

        Result<WidgetSettingsSchema> schema = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );

        schema.IsSuccess.Should().BeTrue(schema.ErrorMessage);
        schema.Value.WidgetKey.Should().Be("custom");
        schema
            .Value.Fields.Select(f => (f.Key, f.Type, f.Default, f.Label.Text))
            .Should()
            .Equal(
                ("fontSize", "number", 24d, "Font size"),
                ("accent", "color", "#ff0066", "Streamer's accent"),
                ("mode", "select", "dark", "Mode")
            );
        schema.Value.Fields[2].Options!.Select(o => o.Value).Should().Equal("dark", "light");
    }

    [Fact]
    public async Task GetDraftSettingsSchema_ReadsTheTypedCodeAndStoresNothing()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        (await service.SaveProjectAsync(channel.ToString(), widget.ToString(), Project(Declared)))
            .IsSuccess.Should()
            .BeTrue();

        Task<Result<WidgetSettingsSchema>> DraftAsync(string code) =>
            service.GetDraftSettingsSchemaAsync(
                channel.ToString(),
                widget.ToString(),
                Project($"<script>{code}</script>").Files
            );

        Result<WidgetSettingsSchema> typed = await DraftAsync(
            "NomNomz.defineSettings({ delay: { default: 3, max: 60 } });"
        );
        Result<WidgetSettingsSchema> halfTyped = await DraftAsync(
            "NomNomz.defineSettings({ delay: { default: 3, ma"
        );
        Result<WidgetSettingsSchema> none = await DraftAsync("const delay = 3;");
        Result<WidgetSettingsSchema> saved = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );

        typed.IsSuccess.Should().BeTrue(typed.ErrorMessage);
        typed
            .Value.Fields.Select(f => (f.Key, f.Default, f.Max))
            .Should()
            .Equal(("delay", 3d, 60d));
        halfTyped.ErrorCode.Should().Be("WIDGET_SETTINGS_INVALID");
        none.ErrorCode.Should().Be("WIDGET_NO_SETTINGS_SCHEMA");
        saved.Value.Fields.Select(f => f.Key).Should().Equal("fontSize", "accent", "mode");
        (await db.WidgetVersions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task GetEffectiveSettings_DefineSettingsDefaults_FillUnsavedKeys()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        (await service.SaveProjectAsync(channel.ToString(), widget.ToString(), Project(Declared)))
            .IsSuccess.Should()
            .BeTrue();

        Result<Dictionary<string, object>> effective = await service.GetEffectiveSettingsAsync(
            channel,
            widget
        );

        effective.IsSuccess.Should().BeTrue(effective.ErrorMessage);
        effective.Value["accent"].Should().Be("#ff0066");
        effective.Value["mode"].Should().Be("dark");
    }

    [Fact]
    public async Task Build_DefineSettingsWithNonLiteralValue_FailsNamingTheLine()
    {
        const string html =
            "<script>\n  const size = 24;\n  NomNomz.defineSettings({\n    fields: [\n      { key: 'a', label: 'A', type: 'number', default: size },\n    ],\n  });\n</script>";
        ProjectDto project = Project(html);

        Result<WidgetBuildOutput> build = await NewBuildService()
            .BuildAsync(new(project.Manifest.ToManifest(), project.Files));

        build.IsFailure.Should().BeTrue();
        build.ErrorCode.Should().Be(CustomWidgetSettingsDeclaration.InvalidCode);
        ProjectBuildError error = ((ProjectBuildFailure)build.ErrorData!).Errors.Single();
        error.File.Should().Be("index.html");
        error.Line.Should().Be(5);
        error.Message.Should().Contain("size").And.Contain("literal");
    }

    [Fact]
    public async Task Build_DefineSettingsWithVariableArgument_FailsNamingTheLine()
    {
        ProjectDto project = Project(
            "<script>\nconst form = {};\nNomNomz.defineSettings(form);\n</script>"
        );

        Result<WidgetBuildOutput> build = await NewBuildService()
            .BuildAsync(new(project.Manifest.ToManifest(), project.Files));

        build.IsFailure.Should().BeTrue();
        ((ProjectBuildFailure)build.ErrorData!).Errors.Single().Line.Should().Be(3);
    }

    [Fact]
    public async Task Build_DefineSettingsMentionedInAComment_ReadsTheRealCall()
    {
        const string html =
            "<script>\n// call NomNomz.defineSettings(form) once\nNomNomz.defineSettings({ fields: [ { key: 'a', label: 'A', type: 'bool', default: true } ] });\n</script>";
        ProjectDto project = Project(html);

        Result<WidgetBuildOutput> build = await NewBuildService()
            .BuildAsync(new(project.Manifest.ToManifest(), project.Files));

        build.IsSuccess.Should().BeTrue(build.ErrorMessage);
        (await CustomWidgetSettingsDeclaration.FromProjectAsync(project.Files, NewBuildService()))!
            .Value.Select(f => f.Key)
            .Should()
            .Equal("a");
    }

    private const string TypedVue = """
        <template><div class="w">{{ settings.fontSize }}</div></template>
        <script setup lang="ts">
        interface Settings { fontSize: number }
        const settings: Settings = NomNomz.defineSettings({
          fields: [{ key: 'fontSize', label: 'Font size', type: 'number', default: 24 }],
        } as const) as unknown as Settings;
        </script>
        """;

    private static ProjectDto VueProject(string sfc) =>
        new(
            new Dictionary<string, string> { ["App.vue"] = sfc },
            new("App.vue", "widget", "vue", [])
        );

    [Fact]
    public async Task GetSettingsSchema_VueScriptSetupLangTs_ReturnsTheDeclaredFields()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        Result<WidgetVersionDetail> saved = await service.SaveProjectAsync(
            channel.ToString(),
            widget.ToString(),
            VueProject(TypedVue)
        );
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);

        Result<WidgetSettingsSchema> schema = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );

        schema.IsSuccess.Should().BeTrue(schema.ErrorMessage);
        schema.Value.Fields.Select(f => (f.Key, f.Default)).Should().Equal(("fontSize", 24d));
    }

    [Fact]
    public async Task GetSettingsSchema_TypeScriptFile_ReturnsTheDeclaredFields()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        ProjectDto project = Project("<div></div>");
        project.Files["settings.ts"] =
            "type Mode = 'dark' | 'light';\nexport const settings = NomNomz.defineSettings({\n  fields: [{ key: 'mode', label: 'Mode', type: 'text', default: 'dark' as Mode }],\n});";
        (await service.SaveProjectAsync(channel.ToString(), widget.ToString(), project))
            .IsSuccess.Should()
            .BeTrue();

        Result<WidgetSettingsSchema> schema = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );

        schema.IsSuccess.Should().BeTrue(schema.ErrorMessage);
        schema.Value.Fields.Select(f => f.Key).Should().Equal("mode");
    }

    [Fact]
    public async Task SaveProject_TypeScriptDefineSettingsWithNonLiteral_FailsNamingFileAndLine()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        const string sfc =
            "<template><div/></template>\n<script setup lang=\"ts\">\nconst size: number = 24;\nNomNomz.defineSettings({\n  fields: [{ key: 'a', label: 'A', type: 'number', default: size }],\n});\n</script>";

        Result<WidgetVersionDetail> saved = await service.SaveProjectAsync(
            channel.ToString(),
            widget.ToString(),
            VueProject(sfc)
        );

        saved.IsFailure.Should().BeTrue();
        saved.ErrorCode.Should().Be(CustomWidgetSettingsDeclaration.InvalidCode);
        ProjectBuildError error = ((ProjectBuildFailure)saved.ErrorData!).Errors.Single();
        error.File.Should().Be("App.vue");
        error.Line.Should().Be(5);
    }

    [Fact]
    public async Task FromProject_NegativeNumberAndPlainTemplate_ReadAsLiterals()
    {
        ProjectDto project = Project(
            "<script>\nNomNomz.defineSettings({ fields: [\n{ key: 'a', label: `A`, type: 'number', default: -5 } ] });\n</script>"
        );

        IReadOnlyList<WidgetSettingsField> fields = (
            await CustomWidgetSettingsDeclaration.FromProjectAsync(project.Files, NewBuildService())
        )!.Value;

        fields.Select(f => (f.Key, f.Default, f.Label.Text)).Should().Equal(("a", -5d, "A"));
    }

    [Fact]
    public async Task Build_DefineSettingsWithTemplateExpression_FailsNamingTheLine()
    {
        ProjectDto project = Project(
            "<script>\nconst x = 'a';\nNomNomz.defineSettings({ fields: [\n{ key: `${x}`, label: 'A', type: 'bool', default: true } ] });\n</script>"
        );

        Result<WidgetBuildOutput> build = await NewBuildService()
            .BuildAsync(new(project.Manifest.ToManifest(), project.Files));

        build.IsFailure.Should().BeTrue();
        ((ProjectBuildFailure)build.ErrorData!).Errors.Single().Line.Should().Be(4);
    }

    [Fact]
    public async Task Build_SettingsJsonAndDefineSettingsTogether_FailsNamingBoth()
    {
        ProjectDto project = Project(Declared, SettingsJson);

        Result<WidgetBuildOutput> build = await NewBuildService()
            .BuildAsync(new(project.Manifest.ToManifest(), project.Files));

        build.IsFailure.Should().BeTrue();
        build.ErrorCode.Should().Be(CustomWidgetSettingsDeclaration.InvalidCode);
        build.ErrorMessage.Should().Contain("settings.json").And.Contain("defineSettings");
    }

    [Fact]
    public async Task GetSettingsSchema_SettingsJsonOnly_StillReturnsItsFields()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);
        (
            await service.SaveProjectAsync(
                channel.ToString(),
                widget.ToString(),
                Project("<div></div>", SettingsJson)
            )
        )
            .IsSuccess.Should()
            .BeTrue();

        Result<WidgetSettingsSchema> schema = await service.GetSettingsSchemaAsync(
            channel.ToString(),
            widget.ToString()
        );

        schema.IsSuccess.Should().BeTrue(schema.ErrorMessage);
        schema.Value.Fields.Select(f => f.Key).Should().Equal("title");
    }

    [Fact]
    public async Task SaveProject_NonLiteralDefineSettings_StoresNoVersion()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        (Guid channel, Guid widget) = await SeedAsync(database);
        await using WidgetTestDbContext db = database.NewContext();
        WidgetService service = NewService(db);

        Result<WidgetVersionDetail> saved = await service.SaveProjectAsync(
            channel.ToString(),
            widget.ToString(),
            Project("<script>NomNomz.defineSettings(load());</script>")
        );

        saved.IsFailure.Should().BeTrue();
        saved.ErrorCode.Should().Be(CustomWidgetSettingsDeclaration.InvalidCode);
        db.WidgetVersions.Count(v => v.WidgetId == widget).Should().Be(0);
    }
}
