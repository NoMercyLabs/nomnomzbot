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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Projects;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Widgets.Bundling;
using NSubstitute;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// Proves the multi-file project model + build (dev-platform.md §4): a project is a file set + manifest, and esbuild
/// resolves cross-file imports into ONE bundle that INCLUDES the imported module's code. Also proves the boundaries —
/// single-file back-compat, the <c>SourceCode → one-file project</c> backfill shape (mirrored by the migration), the
/// dependency allowlist (deny-by-default), a missing entry, and the path-traversal guard.
/// </summary>
public sealed class EsbuildWidgetMultiFileTests : IClassFixture<VueSfcCompilerFixture>
{
    private const string CrossFileMarker = "NNZ_MULTIFILE_MARKER";
    private const string VueLibMarker = "NNZ_VUE_LIB";

    private readonly VueSfcCompilerFixture _fixture;

    public EsbuildWidgetMultiFileTests(VueSfcCompilerFixture fixture) => _fixture = fixture;

    // Real esbuild via the real process runner (path from Widgets:EsbuildPath / PATH), so multi-file bundling runs
    // locally and gates cleanly on CI where the binary may be absent.
    private EsbuildWidgetBuildService RealBuild() =>
        new(
            new ProcessRunner(),
            _fixture.Compiler,
            new WidgetDependencyAllowlist(),
            new ConfigurationBuilder().AddEnvironmentVariables().Build(),
            NullLogger<EsbuildWidgetBuildService>.Instance
        );

    private EsbuildWidgetBuildService FakeBuild(IProcessRunner runner) =>
        new(
            runner,
            _fixture.Compiler,
            new WidgetDependencyAllowlist(),
            new ConfigurationBuilder().Build(),
            NullLogger<EsbuildWidgetBuildService>.Instance
        );

    [Fact]
    public async Task Multi_file_vue_project_with_a_ts_entry_bundles_the_imported_lib_module_into_one_bundle()
    {
        // The entry imports a symbol from a sibling lib/ module and uses it — esbuild must pull the module's code
        // (its distinctive string literal) into the single output bundle.
        Dictionary<string, string> files = new()
        {
            ["index.ts"] =
                "import { GREETING } from './lib/util';\n"
                + "const el = document.createElement('div');\n"
                + "el.textContent = GREETING;\n"
                + "document.body.appendChild(el);\n"
                + "export default {};\n",
            ["lib/util.ts"] = $"export const GREETING: string = '{CrossFileMarker}';\n",
        };
        WidgetBuildInput input = new(new("index.ts", "widget", "vue", []), files);

        Result<WidgetBuildOutput> result = await RealBuild().BuildAsync(input);

        if (result.IsFailure)
        {
            // esbuild absent (binary-less CI) — the build still failed cleanly with the tool-unavailable code, which
            // proves the project was assembled and reached the bundler. The inclusion assertion needs the binary.
            result.ErrorCode.Should().Be("WIDGET_BUILD_TOOL_UNAVAILABLE", result.ErrorMessage);
            return;
        }

        // The imported lib module's code is IN the single bundle — the whole point of cross-file resolution.
        result.Value.CompiledBundle.Should().Contain(CrossFileMarker);
        result.Value.ContentHash.Should().MatchRegex("^[0-9a-f]{64}$");
    }

    [Fact]
    public async Task Single_file_and_multi_file_vue_run_through_the_same_temp_dir_bundler_without_stdin()
    {
        // The course-correction guarantee: a single-file convenience input and a genuine multi-file project reach
        // esbuild the SAME way — materialized to a temp working dir and bundled from the manifest entry, with NO
        // stdin. There is ONE bundling path; it does not branch on file count, and the old single-source stdin path
        // is gone.
        List<ProcessRunRequest> captured = [];
        IProcessRunner runner = Substitute.For<IProcessRunner>();
        runner
            .RunAsync(Arg.Do<ProcessRunRequest>(r => captured.Add(r)), Arg.Any<CancellationToken>())
            .Returns(new ProcessRunResult(true, 0, "(()=>{})();", string.Empty));
        EsbuildWidgetBuildService service = FakeBuild(runner);

        // (a) a one-file project.
        await service.BuildAsync(
            new(
                new("index.ts", "widget", "vue", []),
                new Dictionary<string, string> { ["index.ts"] = "export default {};\n" }
            )
        );
        // (b) genuine multi-file project (entry importing a lib/ module).
        Dictionary<string, string> multiFile = new()
        {
            ["index.ts"] = "import { X } from './lib/x';\nexport default X;\n",
            ["lib/x.ts"] = "export const X = 1;\n",
        };
        await service.BuildAsync(new(new("index.ts", "widget", "vue", []), multiFile));

        captured.Should().HaveCount(2);
        captured.Should().OnlyContain(r => r.FileName == "esbuild");
        captured.Should().OnlyContain(r => r.StandardInput == null); // no stdin single-source path remains
        captured.Should().OnlyContain(r => !string.IsNullOrEmpty(r.WorkingDirectory)); // temp-dir materialization both times
        captured.Should().OnlyContain(r => r.Arguments.Contains("__nnz_mount__.ts")); // bundled from the mount module that imports the entry
        captured.Should().OnlyContain(r => r.Arguments.Contains("--bundle"));
    }

    [Fact]
    public async Task Multi_file_vue_project_bundles_a_non_vue_lib_import_into_the_bundle()
    {
        // A Vue SFC entry that imports a plain .ts helper — the Vue path must compile the SFC AND let esbuild resolve
        // the cross-file helper into the one bundle.
        Dictionary<string, string> files = new()
        {
            ["index.vue"] =
                "<script setup lang=\"ts\">\n"
                + "import { formatLabel } from './lib/format';\n"
                + "const label = formatLabel('hi');\n"
                + "</script>\n"
                + "<template><span class=\"lbl\">{{ label }}</span></template>\n",
            ["lib/format.ts"] =
                $"export function formatLabel(v: string): string {{ return '{VueLibMarker}_' + v; }}\n",
        };
        WidgetBuildInput input = new(new("index.vue", "widget", "vue", []), files);

        Result<WidgetBuildOutput> result = await RealBuild().BuildAsync(input);

        if (result.IsFailure)
        {
            result.ErrorCode.Should().Be("WIDGET_BUILD_TOOL_UNAVAILABLE", result.ErrorMessage);
            return;
        }

        result.Value.CompiledBundle.Should().Contain(VueLibMarker); // the helper's code was bundled in
        result.Value.CompiledBundle.Should().Contain("window.Vue"); // Vue still kept external
    }

    [Theory]
    [InlineData("assets/qr.png")]
    [InlineData("assets/Logo.SVG")]
    [InlineData("assets/startup.mp3")]
    public async Task An_imported_media_file_is_the_link_to_that_file(string path)
    {
        const string link = "/api/v1/assets/file/019f146e-8303-71ef-b698-18d1098d7d7e/bsod-qr";
        Dictionary<string, string> files = new()
        {
            ["index.vue"] =
                "<script setup lang=\"ts\">\n"
                + $"import file from './{path}';\n"
                + "</script>\n"
                + "<template><a :href=\"file\" /></template>\n",
            [path] = $"nnz-asset:{link}\n",
        };

        Result<WidgetBuildOutput> result = await RealBuild()
            .BuildAsync(new(new("index.vue", "widget", "vue", []), files));

        if (result.IsFailure)
        {
            result.ErrorCode.Should().Be("WIDGET_BUILD_TOOL_UNAVAILABLE", result.ErrorMessage);
            return;
        }

        result.Value.CompiledBundle.Should().Contain($"\"{link}\"");
        result.Value.CompiledBundle.Should().NotContain("nnz-asset");
    }

    [Theory]
    [InlineData("alert(1)")]
    [InlineData("nnz-asset:https://evil.example/a.png")]
    [InlineData(
        "nnz-asset:/api/v1/assets/file/019f146e-8303-71ef-b698-18d1098d7d7e/a\";alert(1);\""
    )]
    public async Task A_media_file_that_is_not_a_link_to_a_stored_file_is_refused_by_name(
        string content
    )
    {
        IProcessRunner runner = Substitute.For<IProcessRunner>();
        Dictionary<string, string> files = new()
        {
            ["index.ts"] = "export default {};\n",
            ["assets/qr.png"] = content,
        };

        Result<WidgetBuildOutput> result = await FakeBuild(runner)
            .BuildAsync(new(new("index.ts", "widget", "vue", []), files));

        result.ErrorCode.Should().Be("WIDGET_PROJECT_ASSET_INVALID");
        result
            .ErrorData.Should()
            .BeOfType<ProjectBuildFailure>()
            .Which.Errors.Should()
            .ContainSingle()
            .Which.File.Should()
            .Be("assets/qr.png");
        runner.ReceivedCalls().Should().BeEmpty();
    }

    private const string StoredQr =
        "/api/v1/assets/file/019f146e-8303-71ef-b698-18d1098d7d7e/bsod-qr";
    private const string QrList =
        EsbuildWidgetBuildService.OwnScriptsOnly
        + "<script>window.WIDGET_ASSETS={\"assets/qr.png\":\""
        + StoredQr
        + "\"};</script>";

    // NomNomz.asset('assets/qr.png') reads this list. It comes before every script of the page, after the doctype.
    [Theory]
    [InlineData(
        "<!DOCTYPE html><html><head><title>x</title></head></html>",
        "<!DOCTYPE html><html><head>" + QrList + "<title>x</title></head></html>"
    )]
    [InlineData("<!DOCTYPE html><p>x</p>", "<!DOCTYPE html>" + QrList + "<p>x</p>")]
    [InlineData("<p>x</p>", QrList + "<p>x</p>")]
    public async Task A_plain_html_widget_gets_the_list_of_its_media_files(
        string html,
        string expected
    )
    {
        Dictionary<string, string> files = new()
        {
            ["index.html"] = html,
            ["assets/qr.png"] = $"nnz-asset:{StoredQr}\n",
        };

        Result<WidgetBuildOutput> result = await FakeBuild(Substitute.For<IProcessRunner>())
            .BuildAsync(new(new("index.html", "widget", "vanilla", []), files));

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.Value.CompiledBundle.Should().Be(expected);
    }

    [Fact]
    public async Task A_plain_html_widget_with_a_media_file_that_is_no_link_is_refused()
    {
        Dictionary<string, string> files = new()
        {
            ["index.html"] = "<p>x</p>",
            ["assets/qr.png"] = "</script><script>alert(1)</script>",
        };

        Result<WidgetBuildOutput> result = await FakeBuild(Substitute.For<IProcessRunner>())
            .BuildAsync(new(new("index.html", "widget", "vanilla", []), files));

        result.ErrorCode.Should().Be("WIDGET_PROJECT_ASSET_INVALID");
    }

    [Fact]
    public async Task A_vue_widget_gets_the_list_of_its_media_files_without_an_import()
    {
        Dictionary<string, string> files = new()
        {
            ["index.vue"] = "<template><p>x</p></template>\n",
            ["assets/qr.png"] = $"nnz-asset:{StoredQr}\n",
        };

        Result<WidgetBuildOutput> result = await RealBuild()
            .BuildAsync(new(new("index.vue", "widget", "vue", []), files));

        if (result.IsFailure)
        {
            result.ErrorCode.Should().Be("WIDGET_BUILD_TOOL_UNAVAILABLE", result.ErrorMessage);
            return;
        }

        result
            .Value.CompiledBundle.Should()
            .Contain("window.WIDGET_ASSETS={\"assets/qr.png\":\"" + StoredQr + "\"}");
    }

    [Fact]
    public async Task Single_file_project_still_builds_back_compat()
    {
        const string source = "<div id=\"w\">hi</div><script>NomNomz.on('follow')</script>";

        // A single-file project is a one-entry FilesJson — the exact thing single-file authoring produces.
        Result<WidgetBuildOutput> result = await FakeBuild(Substitute.For<IProcessRunner>())
            .BuildAsync(WidgetBuildInput.SingleFile("vanilla", source));

        result.IsSuccess.Should().BeTrue();
        // The page stays as written, behind the rule that only lets it run the widget's own scripts.
        result.Value.CompiledBundle.Should().Be(EsbuildWidgetBuildService.OwnScriptsOnly + source);
    }

    [Fact]
    public async Task Backfilled_one_file_project_has_the_migration_shape_and_still_compiles()
    {
        // ProjectScaffold.SingleFile is the transformation the SourceCode -> FilesJson+ManifestJson migration mirrors
        // row-for-row. A legacy vanilla source becomes a one-file project keyed by the framework's entry name...
        const string legacySource = "<div>legacy widget</div>";
        (Dictionary<string, string> files, ProjectManifest manifest) = ProjectScaffold.SingleFile(
            "widget",
            "vanilla",
            legacySource
        );

        files.Should().ContainSingle();
        files.Should().ContainKey("index.html");
        files["index.html"].Should().Be(legacySource);
        manifest.Entry.Should().Be("index.html");
        manifest.Kind.Should().Be("widget");
        manifest.Framework.Should().Be("vanilla");
        manifest.Dependencies.Should().BeEmpty();

        // ...and that one-file project still compiles.
        Result<WidgetBuildOutput> result = await FakeBuild(Substitute.For<IProcessRunner>())
            .BuildAsync(new(manifest, files));

        result.IsSuccess.Should().BeTrue();
        result
            .Value.CompiledBundle.Should()
            .Be(EsbuildWidgetBuildService.OwnScriptsOnly + legacySource);
    }

    [Fact]
    public async Task Cross_file_import_of_a_non_allowlisted_dependency_fails_cleanly()
    {
        // A declared dependency outside the allowlist is denied up-front (deny-by-default) — no npm, no esbuild.
        Dictionary<string, string> files = new()
        {
            ["index.ts"] = "import _ from 'lodash';\nexport default () => _.identity(1);\n",
        };
        WidgetBuildInput input = new(new("index.ts", "widget", "vue", ["lodash"]), files);

        IProcessRunner runner = Substitute.For<IProcessRunner>();
        Result<WidgetBuildOutput> result = await FakeBuild(runner).BuildAsync(input);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("WIDGET_DEPENDENCY_NOT_ALLOWED");
        result.ErrorMessage.Should().Contain("lodash");
        // Denied before the bundler is ever launched.
        await runner
            .DidNotReceive()
            .RunAsync(Arg.Any<ProcessRunRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_manifest_entry_absent_from_the_files_fails_cleanly()
    {
        Dictionary<string, string> files = new() { ["index.ts"] = "export default 1;" };
        WidgetBuildInput input = new(new("main.ts", "widget", "vue", []), files);

        Result<WidgetBuildOutput> result = await FakeBuild(Substitute.For<IProcessRunner>())
            .BuildAsync(input);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("WIDGET_PROJECT_ENTRY_MISSING");
    }

    [Fact]
    public async Task A_file_path_that_escapes_the_project_is_rejected_before_touching_disk()
    {
        Dictionary<string, string> files = new() { ["../evil.ts"] = "export default 1;" };
        WidgetBuildInput input = new(new("../evil.ts", "widget", "vue", []), files);

        IProcessRunner runner = Substitute.For<IProcessRunner>();
        Result<WidgetBuildOutput> result = await FakeBuild(runner).BuildAsync(input);

        result.IsFailure.Should().BeTrue();
        result.ErrorCode.Should().Be("WIDGET_PROJECT_PATH_INVALID");
        await runner
            .DidNotReceive()
            .RunAsync(Arg.Any<ProcessRunRequest>(), Arg.Any<CancellationToken>());
    }
}
