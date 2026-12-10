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
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.CustomCode;
using NomNomzBot.Infrastructure.Widgets.Bundling;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// A widget or script is written by a channel owner and built on the shared server. An import must never read a file
/// of that server or load code from another site, so only the project's own files can be imported.
/// </summary>
public sealed class ProjectImportBoundaryTests : IClassFixture<VueSfcCompilerFixture>, IDisposable
{
    private const string Secret = "server-secret-7f3a";

    private readonly VueSfcCompilerFixture _fixture;
    private readonly string _valid = Path.Combine(
        Path.GetTempPath(),
        $"nnz-{Guid.NewGuid():N}.json"
    );
    private readonly string _broken = Path.Combine(
        Path.GetTempPath(),
        $"nnz-{Guid.NewGuid():N}.json"
    );

    public ProjectImportBoundaryTests(VueSfcCompilerFixture fixture)
    {
        _fixture = fixture;
        File.WriteAllText(_valid, $"{{\"key\":\"{Secret}\"}}");
        File.WriteAllText(_broken, Secret);
    }

    public void Dispose()
    {
        File.Delete(_valid);
        File.Delete(_broken);
    }

    public static TheoryData<string, string> Cases()
    {
        TheoryData<string, string> cases = [];
        foreach (string project in new[] { "vue", "vanilla", "script" })
        foreach (string import in new[] { "absolute", "relative", "broken", "web" })
            cases.Add(project, import);
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task An_import_from_outside_the_project_is_refused_and_shows_nothing_of_the_file(
        string project,
        string import
    )
    {
        string address = import switch
        {
            // The project is built in its own folder of the temp dir, next to these files.
            "relative" => "../" + Path.GetFileName(_valid),
            "broken" => "../" + Path.GetFileName(_broken),
            "web" => "https://a.test/a.js",
            _ => _valid.Replace('\\', '/'),
        };
        string code = $"import outside from \"{address}\";\nconsole.log(outside);\n";

        (string? error, string? everything) = await BuildAsync(project, code);

        if (error?.EndsWith("_TOOL_UNAVAILABLE", StringComparison.Ordinal) == true)
            return;
        error.Should().EndWith("_BUILD_FAILED");
        everything.Should().Contain("only the project's own files can be imported");
        everything.Should().NotContain(Secret).And.NotContain("server-secret");
    }

    private async Task<(string? Error, string? Everything)> BuildAsync(string project, string code)
    {
        IConfiguration configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        if (project == "script")
        {
            Result<string> script = await new EsbuildScriptBundler(
                new ProcessRunner(),
                configuration,
                NullLogger<EsbuildScriptBundler>.Instance
            ).BundleAsync(new Dictionary<string, string> { ["index.ts"] = code }, "index.ts");
            return (script.ErrorCode, script.IsSuccess ? script.Value : script.ErrorMessage);
        }

        string entry = project == "vue" ? "index.vue" : "index.html";
        string source = (project == "vue") switch
        {
            true => $"<script setup lang=\"ts\">\n{code}</script>\n<template><p /></template>\n",
            false => $"<p></p><script type=\"module\">{code}</script>",
        };
        Result<WidgetBuildOutput> widget = await new EsbuildWidgetBuildService(
            new ProcessRunner(),
            _fixture.Compiler,
            new WidgetDependencyAllowlist(),
            configuration,
            NullLogger<EsbuildWidgetBuildService>.Instance
        ).BuildAsync(
            new(
                new(entry, "widget", project, []),
                new Dictionary<string, string> { [entry] = source }
            )
        );
        return (
            widget.ErrorCode,
            widget.IsSuccess ? widget.Value.CompiledBundle : widget.ErrorMessage
        );
    }
}
