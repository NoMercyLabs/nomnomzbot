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

using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Proves the widget compile boundary's behaviour: vanilla passes through with a correct cache-bust hash and never
/// shells out; a framework build materializes the project to a temp dir and invokes esbuild from the manifest entry;
/// esbuild's failures and absence surface as honest, coded <see cref="Result"/> failures.
/// </summary>
public sealed class EsbuildWidgetBuildServiceTests
{
    private static EsbuildWidgetBuildService Build(IProcessRunner runner) =>
        Build(runner, Substitute.For<IVueSfcCompiler>());

    private static EsbuildWidgetBuildService Build(IProcessRunner runner, IVueSfcCompiler vue) =>
        new(
            runner,
            vue,
            new WidgetDependencyAllowlist(),
            new ConfigurationBuilder().Build(),
            NullLogger<EsbuildWidgetBuildService>.Instance
        );

    // A vue project whose entry is a plain .ts module (no SFC), so the compiler is never involved and the build goes
    // straight to esbuild through the synthetic mount module.
    private static WidgetBuildInput VueTs(string source) =>
        new(
            new("index.ts", "widget", "vue", []),
            new Dictionary<string, string> { ["index.ts"] = source }
        );

    private static string Sha256Hex(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    [Fact]
    public async Task Vanilla_keeps_the_page_as_written_runs_only_its_own_scripts_and_never_shells_out()
    {
        IProcessRunner runner = Substitute.For<IProcessRunner>();
        EsbuildWidgetBuildService service = Build(runner);
        const string source =
            "<div class=\"alert\">{{name}} followed!</div><script>NomNomz.on('follow')</script>";

        Result<WidgetBuildOutput> result = await service.BuildAsync(
            WidgetBuildInput.SingleFile("vanilla", source)
        );

        result.IsSuccess.Should().BeTrue();
        string page = EsbuildWidgetBuildService.OwnScriptsOnly + source;
        result.Value.CompiledBundle.Should().Be(page);
        result.Value.ContentHash.Should().Be(Sha256Hex(page));
        result.Value.ContentHash.Should().MatchRegex("^[0-9a-f]{64}$");
        // Vanilla is browser-ready — the build tool is never invoked.
        await runner
            .DidNotReceive()
            .RunAsync(Arg.Any<ProcessRunRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Vanilla_hash_is_deterministic_and_distinguishes_sources()
    {
        EsbuildWidgetBuildService service = Build(Substitute.For<IProcessRunner>());

        string hashA1 = (await service.BuildAsync(WidgetBuildInput.SingleFile("vanilla", "A")))
            .Value
            .ContentHash;
        string hashA2 = (await service.BuildAsync(WidgetBuildInput.SingleFile("VANILLA", "A")))
            .Value
            .ContentHash;
        string hashB = (await service.BuildAsync(WidgetBuildInput.SingleFile("vanilla", "B")))
            .Value
            .ContentHash;

        hashA1.Should().Be(hashA2); // same source -> same cache-bust key (framework casing ignored)
        hashA1.Should().NotBe(hashB); // different source -> different key
    }

    [Fact]
    public async Task Vue_materializes_the_project_and_invokes_esbuild_bundling_the_returned_bundle()
    {
        const string bundle = "(()=>{var e=1;})();";
        const string warnings = "▲ [WARNING] Unused import";
        ProcessRunRequest? captured = null;
        IProcessRunner runner = Substitute.For<IProcessRunner>();
        runner
            .RunAsync(Arg.Do<ProcessRunRequest>(r => captured = r), Arg.Any<CancellationToken>())
            .Returns(new ProcessRunResult(true, 0, bundle, warnings));
        EsbuildWidgetBuildService service = Build(runner);

        Result<WidgetBuildOutput> result = await service.BuildAsync(VueTs("export default {};"));

        result.IsSuccess.Should().BeTrue();
        result.Value.CompiledBundle.Should().Be(bundle);
        result.Value.ContentHash.Should().Be(Sha256Hex(bundle));
        result.Value.BuildLog.Should().Be(warnings); // esbuild stderr carries warnings even on success

        // The project was materialized to a temp working dir; esbuild is invoked from the manifest entry file (no
        // stdin — the source is on disk now so cross-file imports resolve).
        captured.Should().NotBeNull();
        captured!.FileName.Should().Be("esbuild");
        captured.StandardInput.Should().BeNull();
        captured.WorkingDirectory.Should().NotBeNullOrEmpty();
        captured.Arguments.Should().Contain("--bundle");
        captured.Arguments.Should().Contain("--format=iife");
        captured.Arguments.Should().Contain("__nnz_mount__.ts"); // the mount module that imports the entry
    }

    [Fact]
    public async Task Vue_build_failure_surfaces_esbuild_stderr()
    {
        IProcessRunner runner = Substitute.For<IProcessRunner>();
        runner
            .RunAsync(Arg.Any<ProcessRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(
                new ProcessRunResult(
                    true,
                    1,
                    string.Empty,
                    "✘ [ERROR] Expected \";\" but found \"}\""
                )
            );
        EsbuildWidgetBuildService service = Build(runner);

        Result<WidgetBuildOutput> result = await service.BuildAsync(VueTs("broken("));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("WIDGET_BUILD_FAILED");
        result.ErrorMessage.Should().Contain("Expected");
    }

    [Fact]
    public async Task Missing_esbuild_binary_returns_an_install_hint()
    {
        IProcessRunner runner = Substitute.For<IProcessRunner>();
        runner
            .RunAsync(Arg.Any<ProcessRunRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ProcessRunResult(false, -1, string.Empty, "No such file"));
        EsbuildWidgetBuildService service = Build(runner);

        Result<WidgetBuildOutput> result = await service.BuildAsync(VueTs("export default {};"));

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("WIDGET_BUILD_TOOL_UNAVAILABLE");
        result.ErrorMessage.Should().Contain("esbuild");
    }

    [Theory]
    [InlineData("svelte")]
    [InlineData("react")]
    [InlineData("React")]
    public async Task Unsupported_frameworks_fail_honestly_rather_than_mis_compiling(
        string framework
    )
    {
        // Svelte and react have no build and runtime support (Vue is supported via IVueSfcCompiler + esbuild).
        IProcessRunner runner = Substitute.For<IProcessRunner>();
        EsbuildWidgetBuildService service = Build(runner);

        Result<WidgetBuildOutput> result = await service.BuildAsync(
            WidgetBuildInput.SingleFile(framework, "source")
        );

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("WIDGET_FRAMEWORK_UNSUPPORTED");
        result.ErrorMessage.Should().ContainEquivalentOf(framework);
        result.ErrorMessage.Should().Contain("vanilla").And.Contain("vue");
        await runner
            .DidNotReceive()
            .RunAsync(Arg.Any<ProcessRunRequest>(), Arg.Any<CancellationToken>());
    }
}
