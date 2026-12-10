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

using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Infrastructure.Widgets;

/// <summary>
/// The starter templates offered when creating a new custom widget — working, SDK-using HTML so a new widget is
/// never a blank editor. All are <c>vanilla</c> (browser-ready, zero build dependency); they call the overlay SDK
/// global (<c>window.NomNomz</c>) the host injects. React/Vue starters follow with the framework build.
/// </summary>
public static class WidgetTemplateCatalogue
{
    private static readonly string Blank = Read("blank.html");
    private static readonly string BlankVue = Read("blank.vue");

    // Real files, so the dashboard's shippedCode.spec.ts holds them to the code editor's strict rules.
    private static string Read(string fileName)
    {
        string resourceName = $"NomNomzBot.Infrastructure.Widgets.Starters.{fileName}";
        using System.IO.Stream stream =
            typeof(WidgetTemplateCatalogue).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException(
                $"Widget starter '{resourceName}' was not found."
            );
        using StreamReader reader = new(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// The source a widget with no saved version opens on, so the editor is never blank and the first save builds.
    /// </summary>
    public static string StarterSource(string framework)
    {
        return string.Equals(framework.Trim(), "vue", StringComparison.OrdinalIgnoreCase) switch
        {
            true => BlankVue,
            false => Blank,
        };
    }

    public static readonly IReadOnlyList<WidgetTemplate> All =
    [
        new(
            "blank",
            "Blank widget",
            "A minimal starting point that greets your newest follower — the place to build anything from.",
            "vanilla",
            Blank
        ),
        new(
            "alerts",
            "Alert box",
            "A centered, animated alert card for follows, subs, resubs, gifts, cheers, and raids.",
            "vanilla",
            Read("alerts.html")
        ),
        new(
            "label",
            "Stat label",
            "A small corner label — shows your latest follower out of the box; retarget it to any stat.",
            "vanilla",
            Read("label.html")
        ),
    ];
}
