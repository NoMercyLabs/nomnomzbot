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
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// A Vue widget imports a library script of its channel as <c>@lib/&lt;slug&gt;</c>, the same way a script does.
/// The tests save through the real <see cref="WidgetService"/> and the real esbuild build, and assert on the stored
/// bundle, the refusal with file and line, the tenant scope and the vanilla refusal.
/// </summary>
public sealed class WidgetLibraryImportTests : IClassFixture<VueSfcCompilerFixture>
{
    private const string LibraryMarker = "NNZ_WIDGET_LIBRARY_MARKER";

    private static readonly FakeTimeProvider Clock = new(new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero));

    private readonly VueSfcCompilerFixture _fixture;

    public WidgetLibraryImportTests(VueSfcCompilerFixture fixture) => _fixture = fixture;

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

    private static async Task<Guid> SeedChannelAsync(WidgetSqliteTestDatabase database)
    {
        Guid channelId = Guid.CreateVersion7();
        await using WidgetTestDbContext db = database.NewContext();
        db.Channels.Add(
            new()
            {
                Id = channelId,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = channelId.ToString("N")[..8],
                Name = "streamer",
                NameNormalized = "streamer",
                OverlayToken = channelId.ToString("N"),
            }
        );
        await db.SaveChangesAsync();
        return channelId;
    }

    private static async Task<Guid> SeedWidgetAsync(
        WidgetSqliteTestDatabase database,
        Guid channelId,
        string framework
    )
    {
        Guid widgetId = Guid.CreateVersion7();
        await using WidgetTestDbContext db = database.NewContext();
        db.Widgets.Add(
            new()
            {
                Id = widgetId,
                BroadcasterId = channelId,
                Name = "Greeter",
                Framework = framework,
                Source = "custom",
                IsEnabled = true,
            }
        );
        await db.SaveChangesAsync();
        return widgetId;
    }

    // A published library, the way CodeScriptService stores one after a valid save.
    private static async Task SeedLibraryAsync(
        WidgetSqliteTestDatabase database,
        Guid channelId,
        string name
    )
    {
        await using WidgetTestDbContext db = database.NewContext();
        CodeScript library = new()
        {
            BroadcasterId = channelId,
            Name = name,
            Kind = CodeScriptKinds.Library,
        };
        Dictionary<string, string> files = new()
        {
            ["index.ts"] =
                $"export function greet(name: string): string {{ return '{LibraryMarker} ' + name; }}\n",
        };
        CodeScriptVersion version = new()
        {
            CodeScriptId = library.Id,
            BroadcasterId = channelId,
            Version = 1,
            SourceCode = files["index.ts"],
            FilesJson = ProjectJson.SerializeFiles(files),
            ManifestJson = ProjectJson.SerializeManifest(
                new("index.ts", CodeScriptKinds.Library, "typescript", [])
            ),
            ValidationStatus = "valid",
        };
        library.CurrentVersionId = version.Id;
        db.CodeScripts.Add(library);
        db.CodeScriptVersions.Add(version);
        await db.SaveChangesAsync();
    }

    private static ProjectDto VueProject(string entrySource) =>
        new(new() { ["index.ts"] = entrySource }, new("index.ts", "widget", "vue", []));

    private const string ImportingEntry =
        "import { greet } from '@lib/greetings';\n"
        + "const el = document.createElement('div');\n"
        + "el.textContent = greet('chat');\n"
        + "document.body.appendChild(el);\n"
        + "export default {};\n";

    private async Task<Result<WidgetVersionDetail>> SaveAsync(
        WidgetSqliteTestDatabase database,
        Guid channel,
        Guid widget,
        ProjectDto project
    )
    {
        await using WidgetTestDbContext db = database.NewContext();
        return await NewService(db)
            .SaveProjectAsync(channel.ToString(), widget.ToString(), project);
    }

    [Fact]
    public async Task AVueWidget_ImportingALibrary_BundlesTheLibraryCode()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid widget = await SeedWidgetAsync(database, channel, "vue");
        await SeedLibraryAsync(database, channel, "Greetings");

        Result<WidgetVersionDetail> result = await SaveAsync(
            database,
            channel,
            widget,
            VueProject(ImportingEntry)
        );

        if (result is { IsFailure: true, ErrorCode: "SERVICE_UNAVAILABLE" })
            return; // No esbuild binary on this machine: the bundle assertion needs it.
        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        await using WidgetTestDbContext read = database.NewContext();
        WidgetVersion stored = await read.WidgetVersions.SingleAsync(v => v.WidgetId == widget);
        stored.CompiledBundle.Should().Contain(LibraryMarker);
        // The stored project is the author's own files; the library is not copied into it.
        ProjectJson.DeserializeFiles(stored.FilesJson)!.Keys.Should().Equal("index.ts");
    }

    [Fact]
    public async Task AVueWidget_ImportingAnUnknownLibrary_FailsWithFileAndLine()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid widget = await SeedWidgetAsync(database, channel, "vue");

        Result<WidgetVersionDetail> result = await SaveAsync(
            database,
            channel,
            widget,
            VueProject("const a = 1;\n" + ImportingEntry)
        );

        result.IsFailure.Should().BeTrue();
        ProjectBuildError error = result
            .ErrorData.Should()
            .BeOfType<ProjectBuildFailure>()
            .Subject.Errors[0];
        error.File.Should().Be("index.ts");
        error.Line.Should().Be(2);
        error.Message.Should().Contain("@lib/greetings");
    }

    [Fact]
    public async Task AVueWidget_NeverSeesALibraryOfAnotherChannel()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid other = await SeedChannelAsync(database);
        Guid widget = await SeedWidgetAsync(database, channel, "vue");
        await SeedLibraryAsync(database, other, "Greetings");

        Result<WidgetVersionDetail> result = await SaveAsync(
            database,
            channel,
            widget,
            VueProject(ImportingEntry)
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("@lib/greetings");
    }

    [Fact]
    public async Task AVanillaWidget_ImportingALibrary_IsRefusedBecauseItHasNoBuildStep()
    {
        using WidgetSqliteTestDatabase database = WidgetSqliteTestDatabase.Open();
        Guid channel = await SeedChannelAsync(database);
        Guid widget = await SeedWidgetAsync(database, channel, "vanilla");
        await SeedLibraryAsync(database, channel, "Greetings");

        Result<WidgetVersionDetail> result = await SaveAsync(
            database,
            channel,
            widget,
            new(
                new() { ["index.js"] = "import { greet } from '@lib/greetings';\n" },
                new("index.js", "widget", "vanilla", [])
            )
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Vue");
    }
}
