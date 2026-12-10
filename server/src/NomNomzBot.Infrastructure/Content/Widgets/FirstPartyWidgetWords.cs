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
using NomNomzBot.Infrastructure.Widgets;

namespace NomNomzBot.Infrastructure.Content.Widgets;

/// <summary>
/// Gives the fields a shipped widget declares in code their translated words. The code holds the English words, the
/// same as <c>strings.xml</c> (a test compares them); the keys follow from the widget, the setting and the choice.
/// </summary>
internal static class FirstPartyWidgetWords
{
    // These choices mean the same on every widget, so their words are shared.
    private static readonly HashSet<string> SharedChoices = ["events", "providers"];

    // The theme and layout settings are the same on every widget that draws, so all their words are shared.
    private static readonly Dictionary<string, string> SharedSettings = new(StringComparer.Ordinal)
    {
        [FirstPartyWidgetCatalogue.ThemeSettingKey] = "theme",
        [FirstPartyWidgetCatalogue.AnchorSettingKey] = "anchor",
        [FirstPartyWidgetCatalogue.EdgeOffsetSettingKey] = "edgeOffset",
        [FirstPartyWidgetCatalogue.ScaleSettingKey] = "scale",
        ["marginTop"] = "marginTop",
        ["marginRight"] = "marginRight",
        ["marginBottom"] = "marginBottom",
        ["marginLeft"] = "marginLeft",
    };

    // The heading in the code, and the name of its translation.
    private static readonly Dictionary<string, string> Sections = new(StringComparer.Ordinal)
    {
        ["Content"] = "content",
        ["Appearance"] = "appearance",
        ["Behavior"] = "behaviour",
        ["Data"] = "data",
        ["Layout"] = "layout",
    };

    /// <summary>The declared field with its translation keys and the catalogue's start value.</summary>
    public static WidgetSettingsField Translate(
        FirstPartyWidgetDefinition widget,
        WidgetSettingsField field
    )
    {
        string prefix = SharedSettings.TryGetValue(field.Key, out string? shared) switch
        {
            true => $"widget.shared.{shared}",
            false => $"widget.{widget.Key}.{field.Key}",
        };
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
        WidgetSettingsField written
    )
    {
        if (shipped is null)
            return written;

        WidgetSettingsField installed = IsWordless(written) ? WithWords(written, shipped) : written;
        return installed with
        {
            Label = installed.Label == shipped.Label ? catalogue.Label : installed.Label,
            Help = installed.Help == shipped.Help ? catalogue.Help : installed.Help,
            Group = installed.Group == shipped.Group ? catalogue.Group : installed.Group,
            Default = Same(installed.Default, shipped.Default) switch
            {
                true => catalogue.Default,
                false => installed.Default,
            },
            Options = Same(installed.Options, shipped.Options) switch
            {
                true => catalogue.Options,
                false => installed.Options,
            },
        };
    }

    /// <summary>
    /// True for a field from an older copy of a shipped widget. That code named its section by the translation
    /// (<c>'content'</c>), had no words, and left the theme and layout settings out.
    /// </summary>
    public static bool IsWordless(WidgetSettingsField field) =>
        field.Group.Text is { } section && Sections.ContainsValue(section);

    /// <summary>True for a theme or layout setting, which an older copy does not declare.</summary>
    public static bool IsShared(string key) => SharedSettings.ContainsKey(key);

    // The shipped words where the older copy has only the ones made from a name. An empty color was "the theme's own".
    private static WidgetSettingsField WithWords(
        WidgetSettingsField field,
        WidgetSettingsField shipped
    ) =>
        field with
        {
            Label = IsMadeFrom(field.Key, field.Label) ? shipped.Label : field.Label,
            Help = field.Help ?? shipped.Help,
            Group = LocalizedText.Verbatim(
                Sections.First(section => section.Value == field.Group.Text).Key
            ),
            Default = field is { Type: "color", Default: "" } ? shipped.Default : field.Default,
            Options = field
                .Options?.Select(option =>
                    IsMadeFrom(option.Value, option.Label) switch
                    {
                        true => shipped.Options?.FirstOrDefault(o => o.Value == option.Value)
                            ?? option,
                        false => option,
                    }
                )
                .ToList(),
        };

    private static bool IsMadeFrom(string name, LocalizedText words) =>
        words.Text == SettingsValuesJson.Readable(name);

    private static LocalizedText GroupOf(
        FirstPartyWidgetDefinition widget,
        WidgetSettingsField field
    ) =>
        field.Group.Text is { } heading && Sections.TryGetValue(heading, out string? section)
            ? new($"widget.group.{section}")
            : throw new InvalidOperationException(
                $"Setting '{field.Key}' of first-party widget '{widget.Key}' needs a section: {string.Join(", ", Sections.Keys)}."
            );

    private static string ChoiceKey(string prefix, string field, string value)
    {
        if (SharedSettings.TryGetValue(field, out string? shared))
            return $"widget.option.{shared}.{value.Replace('-', '_')}";

        return SharedChoices.Contains(field) switch
        {
            true => $"widget.option.{field}.{value}",
            false => $"{prefix}.option.{value}",
        };
    }

    private static bool Same(object? one, object? other) =>
        JsonSerializer.Serialize(one) == JsonSerializer.Serialize(other);
}
