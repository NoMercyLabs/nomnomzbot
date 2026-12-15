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
using NomNomzBot.Application.Obs.Dtos;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Tests.Obs;

/// <summary>
/// Proves the widget-source guard refuses cleanly when OBS answers with a shape it does not expect: the guard reads
/// the real input list and settings answers, and only OBS itself is faked.
/// </summary>
public sealed class ObsWidgetSourceGuardTests
{
    private const string Inputs =
        """[{"inputName":"Pop","inputKind":"browser_source"},{"inputName":"Cam","inputKind":"dshow_input"}]""";

    private static Task<Result<ObsResponse>> Answer(ObsRequest request, string pageSettings) =>
        Task.FromResult(
            Result.Success(
                request.RequestType switch
                {
                    "GetInputList" => new ObsResponse(
                        true,
                        new Dictionary<string, object?> { ["inputs"] = Inputs },
                        null
                    ),
                    _ => new ObsResponse(
                        true,
                        new Dictionary<string, object?> { ["inputSettings"] = pageSettings },
                        null
                    ),
                }
            )
        );

    [Theory]
    [InlineData("""{"url":42}""")]
    [InlineData("""{"url":null}""")]
    [InlineData("""{"url":{"a":1}}""")]
    public async Task A_browser_source_whose_url_is_not_text_is_refused_without_an_exception(
        string settings
    )
    {
        string? refusal = await ObsWidgetSourceGuard.RefusalAsync(
            request => Answer(request, settings),
            "Pop"
        );

        refusal.Should().Contain("does not show a NomNomzBot overlay").And.Contain("Pop");
    }

    [Fact]
    public async Task A_source_that_is_not_a_browser_source_is_refused_and_an_unknown_name_is_free()
    {
        string? camera = await ObsWidgetSourceGuard.RefusalAsync(
            request => Answer(request, "{}"),
            "Cam"
        );
        string? unknown = await ObsWidgetSourceGuard.RefusalAsync(
            request => Answer(request, "{}"),
            "Brand new"
        );

        camera.Should().Contain("not a browser source");
        unknown.Should().BeNull();
    }
}
