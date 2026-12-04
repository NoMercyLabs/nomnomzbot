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
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Tests.Capability;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Application.DevPlatform.Services;
using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// The dashboard editor's browser tests (<c>dashboard/e2e/code-editor-type-checking.spec.ts</c>) type-check against
/// the real SDK typings, kept as files in <c>dashboard/e2e/fixtures/sdk/</c>. The emitter, wired with the production
/// registrations, is the source: this test fails when a file differs from what the emitter writes now, so the
/// editor is never tested against stale types. Set <c>NNZ_WRITE_SDK_TYPES=1</c> and run it to rewrite the files.
/// </summary>
public sealed class EditorSdkFixtureTypesTests
{
    private static readonly Lazy<ISdkTypeEmitter> Emitter = new(BuildEmitter);

    public static TheoryData<string> Fixtures =>
        ["script-command.d.ts.txt", "widget-settings.d.ts.txt"];

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void An_editor_sdk_fixture_matches_what_the_emitter_writes(string fixture)
    {
        string path = Path.Combine(RepoRoot(), "dashboard", "e2e", "fixtures", "sdk", fixture);
        string emitted = Emit(fixture).ReplaceLineEndings("\n");

        if (Environment.GetEnvironmentVariable("NNZ_WRITE_SDK_TYPES") == "1")
            File.WriteAllText(path, emitted);

        File.Exists(path)
            .Should()
            .BeTrue("the fixture is generated: run with NNZ_WRITE_SDK_TYPES=1");
        File.ReadAllText(path)
            .ReplaceLineEndings("\n")
            .Should()
            .Be(
                emitted,
                "the fixture is generated: rerun with NNZ_WRITE_SDK_TYPES=1 to refresh it"
            );
    }

    private static string Emit(string fixture) =>
        fixture switch
        {
            "script-command.d.ts.txt" => Emitter
                .Value.EmitTypeScript(SdkContext.Script, "command")
                .Value,
            "widget-settings.d.ts.txt" => Emitter.Value.EmitWidgetTypeScript(DemoSettings()),
            _ => throw new ArgumentOutOfRangeException(
                nameof(fixture),
                fixture,
                "No emitter for this fixture."
            ),
        };

    // The widget settings the editor tests read: one text field, "accentLabel".
    private static WidgetSettingsSchema DemoSettings() =>
        new(
            "demo",
            "Demo",
            [
                new WidgetSettingsField(
                    "accentLabel",
                    new LocalizedText("demo.label"),
                    "text",
                    new LocalizedText("demo.group"),
                    "hi"
                ),
            ],
            []
        );

    private static ISdkTypeEmitter BuildEmitter()
    {
        IServiceCollection services = new ServiceCollection();
        foreach (ServiceDescriptor descriptor in CapabilityContainer.Services)
            services.Add(descriptor);
        services.AddSingleton<IWidgetEventPayloadRegistry, WidgetEventPayloadRegistry>();
        ServiceProvider provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = false, ValidateScopes = false }
        );
        return provider.GetRequiredService<ISdkTypeEmitter>();
    }

    private static string RepoRoot()
    {
        DirectoryInfo? dir = new(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "dashboard", "e2e")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException(
            $"Could not locate the repository root from {AppContext.BaseDirectory}."
        );
    }
}
