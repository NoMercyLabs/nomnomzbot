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
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Domain.CustomCode.Entities;
using NomNomzBot.Domain.CustomCode.Enums;
using NomNomzBot.Domain.CustomCode.ValueObjects;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.CustomCode.Jint;
using NomNomzBot.Infrastructure.Tests.Identity;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.CustomCode;

/// <summary>
/// A script imports another script's code as <c>@lib/&lt;name&gt;</c>. The tests drive the real
/// <see cref="CodeScriptService"/>, the real esbuild bundler, the real <see cref="ScriptRunner"/> and Jint, and
/// assert on the value the library produced, the refusal with file and line, the tenant scope and that a library
/// never runs.
/// </summary>
public sealed class ScriptLibraryImportTests
{
    private static readonly Guid Channel = Guid.Parse("0192a000-0000-7000-8000-0000000091b1");
    private static readonly Guid OtherChannel = Guid.Parse("0192a000-0000-7000-8000-0000000091b2");
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static CodeScriptService ServiceFor(AuthDbContext db, Guid channel)
    {
        ICurrentTenantService tenantService = Substitute.For<ICurrentTenantService>();
        tenantService.BroadcasterId.Returns(channel);
        return new(
            db,
            tenantService,
            new JintScriptExecutor(),
            ScriptBundlers.Real(),
            new RecordingEventBus(),
            new FakeTimeProvider(Now),
            new WidgetDependencyAllowlist(),
            new ScriptBudget(),
            ScriptBundlers.Stripper()
        );
    }

    private static ProjectDto Project(string kind, Dictionary<string, string> files) =>
        new(files, new("index.ts", kind, "typescript", []));

    private static async Task<Guid> CreateLibraryAsync(
        CodeScriptService sut,
        string name,
        string source
    )
    {
        Result<CodeScriptDetailDto> created = await sut.CreateProjectAsync(
            name,
            null,
            Project("library", new() { ["index.ts"] = source })
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        return created.Value.Id;
    }

    // A rejected create keeps its version for audit; the first stored error carries the file and line.
    private static ScriptValidationError RejectedError(AuthDbContext db)
    {
        CodeScriptVersion version = db.CodeScriptVersions.Single(v =>
            v.ValidationStatus == "rejected"
        );
        List<ScriptValidationError> errors = JsonConvert.DeserializeObject<
            List<ScriptValidationError>
        >(version.ValidationErrorsJson!)!;
        return errors[0];
    }

    private static ScriptRunner RunnerFor(AuthDbContext db) =>
        new(
            db,
            new JintScriptExecutor(),
            new ScriptImportResolutionTests.AllowAllCapabilityBroker(),
            new ScriptImportResolutionTests.NoopScriptExecutionMeter(),
            new ScriptImportResolutionTests.StubHostBridgeFactory(),
            new FakeTimeProvider(Now)
        );

    private static ScriptInvocation Invocation() =>
        new("exec-lib", "u1", "Viewer", [], new Dictionary<string, string>());

    private const string GreetingsSource =
        "export function greet(name: string): string { return 'hello ' + name; }\n";

    [Fact]
    public async Task ImportFromALibrary_RunsTheLibraryCode()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        CodeScriptService sut = ServiceFor(db, Channel);
        await CreateLibraryAsync(sut, "Greetings", GreetingsSource);

        Result<CodeScriptDetailDto> created = await sut.CreateProjectAsync(
            "welcome",
            null,
            Project(
                "script",
                new()
                {
                    ["index.ts"] =
                        "import { greet } from '@lib/greetings';\nbot.send(greet('chat'));\n",
                }
            )
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        Result switchedOn = await sut.SetEnabledAsync(created.Value.Id, true);
        switchedOn.IsSuccess.Should().BeTrue(switchedOn.ErrorMessage);

        Result<ScriptRunResult> run = await RunnerFor(db)
            .RunAsync(created.Value.Id, Channel, Invocation());

        run.IsSuccess.Should().BeTrue(run.ErrorMessage);
        run.Value.Outcome.Should().Be(ScriptExecutionOutcome.Success);
        run.Value.Output.Should().Be("hello chat");
    }

    [Fact]
    public async Task AScriptNamedLikeTheLibraryItImports_IsNoCycle()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        CodeScriptService sut = ServiceFor(db, Channel);
        await CreateLibraryAsync(sut, "Greetings", GreetingsSource);

        // A different name with the same slug as the library ("greetings").
        Result<CodeScriptDetailDto> created = await sut.CreateProjectAsync(
            "Greetings!",
            null,
            Project(
                "script",
                new()
                {
                    ["index.ts"] =
                        "import { greet } from '@lib/greetings';\nbot.send(greet('chat'));\n",
                }
            )
        );
        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
        Result switchedOn = await sut.SetEnabledAsync(created.Value.Id, true);
        switchedOn.IsSuccess.Should().BeTrue(switchedOn.ErrorMessage);

        Result<ScriptRunResult> run = await RunnerFor(db)
            .RunAsync(created.Value.Id, Channel, Invocation());

        run.Value.Output.Should().Be("hello chat");
    }

    [Fact]
    public async Task ImportFromAnUnknownLibrary_FailsTheSaveWithFileAndLine()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        CodeScriptService sut = ServiceFor(db, Channel);

        Result<CodeScriptDetailDto> created = await sut.CreateProjectAsync(
            "welcome",
            null,
            Project(
                "script",
                new()
                {
                    ["index.ts"] =
                        "const x = 1;\nimport { greet } from '@lib/missing';\nbot.send(greet('a'));\n",
                }
            )
        );

        created.IsFailure.Should().BeTrue();
        ScriptValidationError error = RejectedError(db);
        error.File.Should().Be("index.ts");
        error.Line.Should().Be(2);
        error.Message.Should().Contain("@lib/missing");
    }

    [Fact]
    public async Task ALibraryOfAnotherChannel_IsNotFound()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        await CreateLibraryAsync(ServiceFor(db, OtherChannel), "Greetings", GreetingsSource);

        Result<CodeScriptDetailDto> created = await ServiceFor(db, Channel)
            .CreateProjectAsync(
                "welcome",
                null,
                Project(
                    "script",
                    new()
                    {
                        ["index.ts"] =
                            "import { greet } from '@lib/greetings';\nbot.send(greet('a'));\n",
                    }
                )
            );

        created.IsFailure.Should().BeTrue();
        ScriptValidationError error = RejectedError(db);
        error.File.Should().Be("index.ts");
        error.Line.Should().Be(1);
        error.Message.Should().Contain("@lib/greetings");
    }

    [Fact]
    public async Task ALibraryImportingItself_FailsWithFileAndLine()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        CodeScriptService sut = ServiceFor(db, Channel);

        Result<CodeScriptDetailDto> created = await sut.CreateProjectAsync(
            "Loop",
            null,
            Project(
                "library",
                new()
                {
                    ["index.ts"] =
                        "export const a = 1;\nimport { a as b } from '@lib/loop';\nexport const c = b;\n",
                }
            )
        );

        created.IsFailure.Should().BeTrue();
        ScriptValidationError error = RejectedError(db);
        error.File.Should().Be("index.ts");
        error.Line.Should().Be(2);
        error.Message.Should().Contain("cycle");
    }

    [Theory]
    [InlineData("/** Use it with: import { greet } from '@lib/greetings'; */\n")]
    [InlineData("// import { greet } from '@lib/greetings';\n")]
    [InlineData("export const tip = \"import { greet } from '@lib/greetings';\";\n")]
    public async Task AnImportInACommentOrAText_IsNotAnImport(string line)
    {
        AuthDbContext db = AuthTestBuilder.NewContext();

        await CreateLibraryAsync(ServiceFor(db, Channel), "Greetings", line + GreetingsSource);
    }

    [Fact]
    public async Task ADefaultExportInAComment_DoesNotBreakTheWidgetsThatImportTheLibrary()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        CodeScriptService sut = ServiceFor(db, Channel);
        await CreateLibraryAsync(
            sut,
            "Greetings",
            "// No export default here.\n" + GreetingsSource
        );

        Result<CodeScriptDetailDto> created = await sut.CreateProjectAsync(
            "welcome",
            null,
            Project(
                "script",
                new()
                {
                    ["index.ts"] =
                        "import { greet } from '@lib/greetings';\nbot.send(greet('chat'));\n",
                }
            )
        );

        created.IsSuccess.Should().BeTrue(created.ErrorMessage);
    }

    [Theory]
    [InlineData("const site ='https://nomnomz.bot'; import { greet } from '@lib/greetings';\n")]
    [InlineData("const images = 'image/*';\nimport { greet } from '@lib/greetings';\n")]
    [InlineData("/* don't */ import { greet } from '@lib/greetings';\n")]
    public void ARealImportAfterATextOrAComment_IsStillFound(string source)
    {
        ScriptLibraryResolver
            .ImportsALibrary(new Dictionary<string, string> { ["index.ts"] = source })
            .Should()
            .BeTrue();
    }

    [Fact]
    public async Task ListLibraries_GivesTheEditorEachPublishedLibraryOfTheChannelWithItsFiles()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        CodeScriptService sut = ServiceFor(db, Channel);
        await CreateLibraryAsync(sut, "My Greetings!", GreetingsSource);
        await CreateLibraryAsync(ServiceFor(db, OtherChannel), "Theirs", "export const x = 1;\n");
        await sut.CreateProjectAsync(
            "welcome",
            null,
            Project("script", new() { ["index.ts"] = "bot.send('hi');\n" })
        );

        Result<IReadOnlyList<ScriptLibraryDto>> listed = await sut.ListLibrariesAsync();

        listed.IsSuccess.Should().BeTrue(listed.ErrorMessage);
        ScriptLibraryDto library = listed.Value.Should().ContainSingle().Subject;
        library.Slug.Should().Be("my-greetings");
        library.Name.Should().Be("My Greetings!");
        library.Entry.Should().Be("index.ts");
        library
            .Files.Should()
            .Equal(new Dictionary<string, string> { ["index.ts"] = GreetingsSource });
    }

    [Fact]
    public async Task ALibrary_NeverRunsAndCannotBeSwitchedOn()
    {
        AuthDbContext db = AuthTestBuilder.NewContext();
        CodeScriptService sut = ServiceFor(db, Channel);
        Guid libraryId = await CreateLibraryAsync(sut, "Greetings", GreetingsSource);

        Result switchedOn = await sut.SetEnabledAsync(libraryId, true);
        switchedOn.IsFailure.Should().BeTrue();
        switchedOn.ErrorCode.Should().Be("SCRIPT_IS_LIBRARY");

        // Even a row forced on in storage is refused by the run path.
        CodeScript row = db.CodeScripts.Single(s => s.Id == libraryId);
        row.IsEnabled = true;
        await db.SaveChangesAsync();

        Result<ScriptRunResult> run = await RunnerFor(db)
            .RunAsync(libraryId, Channel, Invocation());

        run.IsFailure.Should().BeTrue();
        run.ErrorCode.Should().Be("SCRIPT_IS_LIBRARY");
    }
}
