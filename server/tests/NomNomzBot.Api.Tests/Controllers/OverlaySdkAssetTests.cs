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
using Jint;

namespace NomNomzBot.Api.Tests.Controllers;

/// <summary>
/// <c>NomNomz.asset(path)</c> gives the link of an image or sound in the widget's own files, so a plain HTML widget
/// can use one without an import. The editor preview SDK carries the same helper, so both run the same cases.
/// </summary>
public sealed class OverlaySdkAssetTests
{
    private const string Link = "/api/v1/assets/file/019f146e-8303-71ef-b698-18d1098d7d7e/qr-1";

    private static Engine Pick(string sdk)
    {
        Engine engine = sdk == "live" ? OverlaySdkRuntime.Connected().Engine : Preview();
        // The build puts this list in the bundle, which runs after the SDK.
        engine.Execute($"window.WIDGET_ASSETS = {{ 'assets/qr.png': '{Link}' }};");
        return engine;
    }

    private static Engine Preview()
    {
        Engine engine = new();
        engine.Execute(
            """
            var window = this;
            var __told = [];
            window.addEventListener = function () {};
            window.parent = { postMessage: function (m) { __told.push(m.__nnzPreview); } };
            """
        );
        engine.Execute(
            File.ReadAllText(
                Path.Combine(AppContext.BaseDirectory, "Assets", "editor", "preview-sdk.js")
            )
        );
        return engine;
    }

    [Theory]
    [InlineData("live", "assets/qr.png")]
    [InlineData("live", "./assets/qr.png")]
    [InlineData("live", "/assets/qr.png")]
    [InlineData("preview", "assets/qr.png")]
    [InlineData("preview", "./assets/qr.png")]
    [InlineData("preview", "/assets/qr.png")]
    public void A_project_file_gives_its_link(string sdk, string path)
    {
        Pick(sdk).Evaluate($"NomNomz.asset('{path}')").ToString().Should().Be(Link);
    }

    [Theory]
    [InlineData("live", "assets/gone.png")]
    [InlineData("live", "toString")]
    [InlineData("preview", "assets/gone.png")]
    [InlineData("preview", "toString")]
    public void A_file_the_widget_does_not_have_gives_empty_text(string sdk, string path)
    {
        Pick(sdk).Evaluate($"NomNomz.asset('{path}')").ToString().Should().BeEmpty();
    }

    [Fact]
    public void The_preview_names_the_missing_file_to_the_author()
    {
        Engine preview = Pick("preview");
        preview.Execute("NomNomz.asset('assets/gone.png')");

        preview
            .Evaluate("__told.map(function (t) { return t.kind + ' ' + t.message; }).join('|')")
            .ToString()
            .Should()
            .Be("error asset: this widget has no file 'assets/gone.png'.");
    }
}
