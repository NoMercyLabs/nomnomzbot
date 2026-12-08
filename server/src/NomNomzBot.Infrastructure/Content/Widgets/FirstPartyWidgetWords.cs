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
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Infrastructure.Localization;

namespace NomNomzBot.Infrastructure.Content.Widgets;

/// <summary>
/// Gives the fields a shipped widget declares in code their translated words. The code holds no words: the keys follow
/// from the widget, the setting and the choice, and a field has help when its help key has a text.
/// </summary>
internal static class FirstPartyWidgetWords
{
    // These choices mean the same on every widget, so their words are shared.
    private static readonly HashSet<string> SharedChoices = ["events", "providers"];

    private static readonly HashSet<string> Sections =
    [
        "content",
        "appearance",
        "behaviour",
        "data",
        "layout",
    ];

    /// <summary>The declared field with its translation keys and the catalogue's start value.</summary>
    public static WidgetSettingsField Translate(
        FirstPartyWidgetDefinition widget,
        WidgetSettingsField field
    )
    {
        string prefix = $"widget.{widget.Key}.{field.Key}";
        string help = $"{prefix}.help";
        return field with
        {
            Label = new($"{prefix}.label"),
            Help = EnglishStrings.Has(help) ? new(help) : null,
            Group = GroupOf(widget, field),
            Default = widget.DefaultSettings[field.Key],
            Options = field
                .Options?.Select(option => new WidgetSettingsFieldOption(
                    option.Value,
                    new(ChoiceKey(prefix, field.Key, option.Value))
                ))
                .ToList(),
        };
    }

    /// <summary>
    /// The field an installed copy declares. Every part that is still the shipped one keeps its translated words and
    /// start value; a part the streamer changed in the code wins.
    /// </summary>
    public static WidgetSettingsField Installed(
        WidgetSettingsField catalogue,
        WidgetSettingsField? shipped,
        WidgetSettingsField installed
    ) =>
        shipped is null
            ? installed
            : installed with
            {
                Label = installed.Label == shipped.Label ? catalogue.Label : installed.Label,
                Help = installed.Help == shipped.Help ? catalogue.Help : installed.Help,
                Group = installed.Group == shipped.Group ? catalogue.Group : installed.Group,
                Default = Same(installed.Default, shipped.Default)
                    ? catalogue.Default
                    : installed.Default,
                Options = Same(installed.Options, shipped.Options)
                    ? catalogue.Options
                    : installed.Options,
            };

    private static LocalizedText GroupOf(
        FirstPartyWidgetDefinition widget,
        WidgetSettingsField field
    ) =>
        field.Group.Text is { } section && Sections.Contains(section)
            ? new($"widget.group.{section}")
            : throw new InvalidOperationException(
                $"Setting '{field.Key}' of first-party widget '{widget.Key}' needs a section: {string.Join(", ", Sections)}."
            );

    private static string ChoiceKey(string prefix, string field, string value) =>
        SharedChoices.Contains(field)
            ? $"widget.option.{field}.{value}"
            : $"{prefix}.option.{value}";

    private static bool Same(object? one, object? other) =>
        JsonSerializer.Serialize(one) == JsonSerializer.Serialize(other);
}
