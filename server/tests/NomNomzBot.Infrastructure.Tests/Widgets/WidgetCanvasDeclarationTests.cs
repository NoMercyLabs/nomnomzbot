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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Widgets;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>The size in <c>NomNomz.defineCanvas({ width, height })</c> is read from the code, never run.</summary>
public sealed class WidgetCanvasDeclarationTests
{
    private static Result<ObsBrowserSource?> Read(string script) =>
        WidgetCanvasDeclaration.Read(
            new Dictionary<string, string>
            {
                ["index.vue"] =
                    $"<template><p>Don't</p></template>\n<script setup lang=\"ts\">\n{script}\n</script>",
            }
        );

    [Theory]
    [InlineData("NomNomz.defineCanvas({ width: 800, height: 300 });")]
    [InlineData("nnz.defineCanvas({\n  height: 300, // px\n  width: 800,\n});")]
    [InlineData(
        "const u: string = 'https://x.y'; // it's\n// defineCanvas({ width: 1, height: 1 })\ndefineCanvas({ width: 800, height: 300 })"
    )]
    public void The_size_is_read_from_the_call(string script)
    {
        Read(script).Value.Should().Be(new ObsBrowserSource(800, 300, false, false));
    }

    [Theory]
    [InlineData("NomNomz.defineCanvas({ width: 800, height: 300, audio: true });", true)]
    [InlineData("NomNomz.defineCanvas({ audio: true, width: 800, height: 300 });", true)]
    [InlineData("NomNomz.defineCanvas({ width: 800, height: 300, audio: false });", false)]
    public void A_widget_that_declares_sound_has_obs_control_its_audio(string script, bool audio)
    {
        Read(script).Value.Should().Be(new ObsBrowserSource(800, 300, audio, false));
    }

    [Theory]
    [InlineData("const a = 1;")]
    [InlineData("// NomNomz.defineCanvas({ width: 800, height: 300 });")]
    [InlineData("/* NomNomz.defineCanvas({ width: 800, height: 300 }); */")]
    [InlineData("const text = 'defineCanvas({ width: 800, height: 300 })';")]
    public void No_call_in_the_code_declares_no_size(string script)
    {
        Result<ObsBrowserSource?> canvas = Read(script);

        canvas.IsSuccess.Should().BeTrue();
        canvas.Value.Should().BeNull();
    }

    [Theory]
    [InlineData("NomNomz.defineCanvas({ width: size, height: 300 });")]
    [InlineData("NomNomz.defineCanvas({ width: 800 });")]
    [InlineData("NomNomz.defineCanvas({ width: 800, width: 800 });")]
    [InlineData("NomNomz.defineCanvas({ width: 0, height: 300 });")]
    [InlineData("NomNomz.defineCanvas({ width: 99999, height: 300 });")]
    [InlineData("NomNomz.defineCanvas();")]
    public void A_size_that_cannot_be_read_names_the_file_and_line(string script)
    {
        Result<ObsBrowserSource?> canvas = Read(script);

        canvas.IsFailure.Should().BeTrue();
        canvas.ErrorCode.Should().Be(WidgetCanvasDeclaration.InvalidCode);
        canvas.ErrorMessage.Should().StartWith("index.vue:3: defineCanvas needs a width");
    }
}
