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

using System.Text.Json;
using FluentAssertions;
using NomNomzBot.Infrastructure.Content.Widgets;
using NomNomzBot.Infrastructure.Platform.Pipeline;

namespace NomNomzBot.Infrastructure.Tests.Widgets;

/// <summary>
/// The dashboard builds the words for an overlay surface from its key. A surface without words shows the raw
/// key path on screen, so every surface the server knows must have words in every dashboard language. The
/// lists come from the server itself, so a new surface cannot be left out of this test.
/// </summary>
public sealed class OverlaySurfaceWordsTests
{
    [Theory]
    [InlineData("en")]
    [InlineData("nl")]
    public void Every_system_surface_has_a_name_and_a_detail_on_the_obs_page(string language)
    {
        using JsonDocument words = DashboardWords.Read(
            "views",
            "dashboard",
            "obs",
            "i18n",
            $"{language}.json"
        );

        List<string> missing =
        [
            .. FirstPartyWidgetCatalogue
                .SystemSurfaceNaturalKeys.SelectMany(key =>
                    new[]
                    {
                        $"dashboard.obs.required.surfaces.{key}.name",
                        $"dashboard.obs.required.surfaces.{key}.detail",
                    }
                )
                .Where(path => DashboardWords.At(words.RootElement, path) is null),
        ];

        missing.Should().BeEmpty();
    }

    [Theory]
    [InlineData("en")]
    [InlineData("nl")]
    public void Every_surface_a_pipeline_step_needs_has_a_name_in_the_missing_source_popup(
        string language
    )
    {
        using JsonDocument words = DashboardWords.Read("i18n", "locales", $"{language}.json");

        List<string> missing =
        [
            .. OverlayOutputActions
                .Surfaces.Select(key => $"common.missingSources.surfaces.{key}")
                .Where(path => DashboardWords.At(words.RootElement, path) is null),
        ];

        missing.Should().BeEmpty();
    }
}
