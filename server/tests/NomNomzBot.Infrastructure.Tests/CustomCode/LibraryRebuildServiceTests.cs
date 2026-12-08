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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Domain.Music.Interfaces;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Domain.Widgets.Entities;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Tests.Widgets;
using NomNomzBot.Infrastructure.Widgets;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// A changed library reaches everything that uses it. The tests save through the real script and widget services
/// and the real esbuild build, and assert on the code that is live afterward.
/// </summary>
public sealed class LibraryRebuildServiceTests : IClassFixture<VueSfcCompilerFixture>, IDisposable
{
    private static readonly FakeTimeProvider Clock = new(new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));

    private readonly Guid _channel = Guid.CreateVersion7();
    private readonly WidgetSqliteTestDatabase _database = WidgetSqliteTestDatabase.Open();
    private readonly WidgetTestDbContext _db;
    private readonly CodeScriptService _scripts;
    private readonly WidgetService _widgets;
    private readonly LibraryRebuildService _sut;

    public LibraryRebuildServiceTests(VueSfcCompilerFixture fixture)
    {
        _db = _database.NewContext();
        _db.Channels.Add(
            new()
            {
                Id = _channel,
                OwnerUserId = Guid.CreateVersion7(),
                TwitchChannelId = "12345678",
                Name = "streamer",
                NameNormalized = "streamer",
                OverlayToken = _channel.ToString("N"),
            }
        );
        _db.SaveChanges();

        ICurrentTenantService tenant = Substitute.For<ICurrentTenantService>();
        tenant.BroadcasterId.Returns(_channel);
        _scripts = new(
            _db,
            tenant,
            new JintScriptExecutor(),
            ScriptBundlers.Real(),
            new RecordingEventBus(),
            Clock,
            new WidgetDependencyAllowlist(),
            new ScriptBudget(),
            ScriptBundlers.Stripper()
        );
        _widgets = new(
            _db,
            new ConfigurationBuilder().Build(),
            Substitute.For<IEventBus>(),
            new EsbuildWidgetBuildService(
                new ProcessRunner(),
                fixture.Compiler,
                new WidgetDependencyAllowlist(),
                new ConfigurationBuilder().AddEnvironmentVariables().Build(),
                NullLogger<EsbuildWidgetBuildService>.Instance
            ),
            new WidgetSettingsSchemaProvider(),
            Clock,
            Substitute.For<IMusicService>(),
            Substitute.For<IScriptStorageService>(),
            new PipelineStepReferenceScanner(_db),
            Substitute.For<IOverlayPresenceRegistry>(),
            Substitute.For<IPlaybackStateReader>()
        );
        _sut = new(_db, _scripts, _widgets);
    }

    public void Dispose()
    {
        _db.Dispose();
        _database.Dispose();
    }

    private static ProjectDto Project(string kind, string framework, string source) =>
        new(new() { ["index.ts"] = source }, new("index.ts", kind, framework, []));

    private static string Greeting(string text) =>
        $"export function greet(name: string): string {{ return '{text} ' + name; }}\n";

    private async Task<Guid> CreateAsync(string name, string source, string? kind = null)
    {
        Result<CodeScriptDetailDto> created = await _scripts.CreateAsync(
            new(name, null, source, kind)
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        return created.Value.Id;
    }

    private async Task<Guid> CreateWidgetAsync(string name, string source)
    {
        Widget widget = new()
        {
            Id = Guid.CreateVersion7(),
            BroadcasterId = _channel,
            Name = name,
            Framework = "vue",
            Source = "custom",
            IsEnabled = true,
        };
        _db.Widgets.Add(widget);
        await _db.SaveChangesAsync();
        await SaveWidgetAsync(widget.Id, source);
        return widget.Id;
    }

    private async Task SaveWidgetAsync(Guid id, string source)
    {
        Result<WidgetVersionDetail> saved = await _widgets.SaveProjectAsync(
            _channel.ToString(),
            id.ToString(),
            Project("widget", "vue", source)
        );
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
    }

    private async Task SaveLibraryAsync(Guid id, string source)
    {
        Result<CodeScriptVersionDto> saved = await _scripts.SaveProjectAsync(
            id,
            Project("library", "typescript", source)
        );
        saved.IsSuccess.Should().BeTrue(saved.ErrorMessage);
    }

    private async Task<string> LiveScriptAsync(Guid id) =>
        await (
            from script in _db.CodeScripts
            join version in _db.CodeScriptVersions on script.CurrentVersionId equals version.Id
            where script.Id == id
            select version.CompiledJs
        ).SingleAsync() ?? string.Empty;

    private async Task<string> LiveWidgetAsync(Guid id) =>
        await (
            from widget in _db.Widgets
            join version in _db.WidgetVersions on widget.ActiveVersionId equals version.Id
            where widget.Id == id
            select version.CompiledBundle
        ).SingleAsync() ?? string.Empty;

    private const string ScriptUser =
        "import { greet } from '@lib/greetings';\nbot.send(greet('chat'));\n";

    private const string WidgetUser =
        "import { greet } from '@lib/greetings';\ndocument.title = greet('chat');\nexport default {};\n";

    [Fact]
    public async Task AChangedLibrary_IsLiveInEveryScriptAndWidgetThatUsesIt()
    {
        Guid library = await CreateAsync("Greetings", Greeting("OLD_TEXT"), "library");
        Guid direct = await CreateAsync("Direct", ScriptUser);
        await CreateAsync("Polite", "export { greet } from '@lib/greetings';\n", "library");
        Guid through = await CreateAsync(
            "Through",
            "import { greet } from '@lib/polite';\nbot.send(greet('chat'));\n"
        );
        Guid widget = await CreateWidgetAsync("Banner", WidgetUser);
        await CreateAsync("Unrelated", "bot.send('hi');\n");
        (await LiveWidgetAsync(widget)).Should().Contain("OLD_TEXT");
        await _scripts.SetEnabledAsync(direct, true);

        await SaveLibraryAsync(library, Greeting("NEW_TEXT"));
        IReadOnlyList<LibraryRebuildDto> rebuilt = await _sut.RebuildUsersAsync(library);

        rebuilt
            .Should()
            .Equal(
                new LibraryRebuildDto(widget, "Banner", "widget", null),
                new LibraryRebuildDto(direct, "Direct", "script", null),
                new LibraryRebuildDto(through, "Through", "script", null)
            );
        foreach (
            string live in new[]
            {
                await LiveScriptAsync(direct),
                await LiveScriptAsync(through),
                await LiveWidgetAsync(widget),
            }
        )
            live.Should().Contain("NEW_TEXT").And.NotContain("OLD_TEXT");
        (await _db.CodeScripts.SingleAsync(s => s.Id == direct)).IsEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task ALibraryChangeThatBreaksAWidget_KeepsItsOldBuildAndNamesTheProblem()
    {
        Guid library = await CreateAsync("Greetings", Greeting("OLD_TEXT"), "library");
        Guid widget = await CreateWidgetAsync("Banner", WidgetUser);

        await SaveLibraryAsync(library, "export const somethingElse = 1;\n");
        IReadOnlyList<LibraryRebuildDto> rebuilt = await _sut.RebuildUsersAsync(library);

        LibraryRebuildDto failed = rebuilt.Should().ContainSingle().Subject;
        failed.Name.Should().Be("Banner");
        failed.Error.Should().NotBeNullOrEmpty();
        (await LiveWidgetAsync(widget)).Should().Contain("OLD_TEXT");
    }

    [Fact]
    public async Task AWidgetOnAnOlderVersion_IsBuiltFromThatVersion()
    {
        Guid library = await CreateAsync("Greetings", Greeting("OLD_TEXT"), "library");
        Guid widget = await CreateWidgetAsync("Banner", WidgetUser);
        Guid? older = (await _db.Widgets.SingleAsync(w => w.Id == widget)).ActiveVersionId;
        await SaveWidgetAsync(widget, "document.body.id = 'NEWER_CODE';\n" + WidgetUser);
        Result<WidgetDetail> back = await _widgets.RollbackAsync(
            _channel.ToString(),
            widget.ToString(),
            older!.Value.ToString()
        );
        back.IsSuccess.Should().BeTrue(back.ErrorMessage);

        await SaveLibraryAsync(library, Greeting("NEW_TEXT"));
        await _sut.RebuildUsersAsync(library);

        (await LiveWidgetAsync(widget)).Should().Contain("NEW_TEXT").And.NotContain("NEWER_CODE");
    }

    [Fact]
    public async Task ALibraryInUse_CannotBeDeleted_AndTheRefusalNamesItsUsers()
    {
        Guid library = await CreateAsync("Greetings", Greeting("hello"), "library");
        await CreateAsync("Direct", ScriptUser);
        await CreateWidgetAsync("Banner", WidgetUser);

        Result deleted = await _scripts.DeleteAsync(library);

        deleted.ErrorCode.Should().Be("CODE_SCRIPT_IN_USE");
        deleted.ErrorMessage.Should().Contain("Banner, Direct");
        (await _db.CodeScripts.AnyAsync(s => s.Id == library)).Should().BeTrue();
    }

    [Theory]
    [InlineData("greetings!", "ALREADY_EXISTS")]
    [InlineData("!!!", "VALIDATION_FAILED")]
    public async Task ANewLibrary_NeedsItsOwnImportName(string name, string code)
    {
        await CreateAsync("Greetings", Greeting("hello"), "library");

        Result<CodeScriptDetailDto> created = await _scripts.CreateAsync(
            new(name, null, Greeting("hey"), "library")
        );

        created.ErrorCode.Should().Be(code);
        (await _db.CodeScripts.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task ANewVersionOfALibrary_StaysALibrary()
    {
        Guid library = await CreateAsync("Greetings", Greeting("hello"), "library");

        await _scripts.CreateVersionAsync(library, new(Greeting("hey"), true));

        Result<ProjectDto> project = await _scripts.GetProjectAsync(library);
        project.Value.Manifest.Kind.Should().Be("library");
        project.Value.Manifest.Entry.Should().Be("index.ts");
    }
}
