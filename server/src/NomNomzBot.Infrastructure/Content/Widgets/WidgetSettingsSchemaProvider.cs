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

using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Infrastructure.Content.Widgets;

/// <summary>
/// The settings form of every first-party widget: the fields its own code declares, plus the shared theme and
/// layout fields. The words are translation keys; the text lives in <c>strings.xml</c>.
/// </summary>
public sealed class WidgetSettingsSchemaProvider : IWidgetSettingsSchemaProvider
{
    // Control types the dashboard's generic form renders (kept in sync with the frontend field renderer). The
    // bool/text literals live inline in their factories; the rest are named here where they are reused.
    private const string Number = "number";
    private const string Select = "select";

    // Field groups the form sections by — each a LocalizedText KEY (S-SCHEMA-I18N-redesign); the display text
    // lives in strings.xml/values-nl/strings.xml under the same widget.group.* namespace.
    private static readonly LocalizedText Appearance = new("widget.group.appearance");
    private static readonly LocalizedText Layout = new("widget.group.layout");

    // The nine places an overlay can sit; the same words on every sized widget.
    private static readonly IReadOnlyList<WidgetSettingsFieldOption> AnchorOptions =
    [
        .. FirstPartyWidgetCatalogue.Anchors.Select(anchor => SharedOption("anchor", anchor)),
    ];

    // The theme choice is the same field on every widget that draws, so its words are shared, not per widget.
    private static readonly IReadOnlyList<WidgetSettingsFieldOption> ThemeOptions =
    [
        .. FirstPartyWidgetCatalogue.Themes.Select(theme => SharedOption("theme", theme)),
    ];

    private readonly IReadOnlyList<WidgetSettingsSchema> _all;
    private readonly Dictionary<string, WidgetSettingsSchema> _byKey;

    public WidgetSettingsSchemaProvider()
    {
        _all =
        [
            .. FirstPartyWidgetCatalogue.All.Select(definition => new WidgetSettingsSchema(
                definition.Key,
                definition.Name,
                WithTheme(definition, DeclaredFields(definition)),
                definition.DefaultEventSubscriptions
            )),
        ];
        _byKey = _all.ToDictionary(schema => schema.WidgetKey, StringComparer.Ordinal);
    }

    private static IReadOnlyList<WidgetSettingsField> WithTheme(
        FirstPartyWidgetDefinition d,
        IReadOnlyList<WidgetSettingsField> fields
    ) =>
        d.DefaultSettings.ContainsKey(FirstPartyWidgetCatalogue.ThemeSettingKey)
            ?
            [
                new(
                    FirstPartyWidgetCatalogue.ThemeSettingKey,
                    new("widget.shared.theme.label"),
                    Select,
                    Appearance,
                    DefaultOf(d, FirstPartyWidgetCatalogue.ThemeSettingKey),
                    new("widget.shared.theme.help"),
                    ThemeOptions
                ),
                .. LayoutFields(d),
                .. fields,
            ]
            : fields;

    // The layout block every sized overlay shares: where it sits in its browser source, how far from that edge, and
    // how large. A full-screen overlay and a sound-only one have no anchor in their settings, so they get none.
    private static IReadOnlyList<WidgetSettingsField> LayoutFields(FirstPartyWidgetDefinition d) =>
        d.DefaultSettings.ContainsKey(FirstPartyWidgetCatalogue.AnchorSettingKey)
            ?
            [
                new(
                    FirstPartyWidgetCatalogue.AnchorSettingKey,
                    new("widget.shared.anchor.label"),
                    Select,
                    Layout,
                    DefaultOf(d, FirstPartyWidgetCatalogue.AnchorSettingKey),
                    new("widget.shared.anchor.help"),
                    AnchorOptions
                ),
                new(
                    FirstPartyWidgetCatalogue.EdgeOffsetSettingKey,
                    new("widget.shared.edgeOffset.label"),
                    Number,
                    Layout,
                    DefaultOf(d, FirstPartyWidgetCatalogue.EdgeOffsetSettingKey),
                    new("widget.shared.edgeOffset.help"),
                    null,
                    0,
                    2000,
                    1
                ),
                new(
                    FirstPartyWidgetCatalogue.ScaleSettingKey,
                    new("widget.shared.scale.label"),
                    Number,
                    Layout,
                    DefaultOf(d, FirstPartyWidgetCatalogue.ScaleSettingKey),
                    new("widget.shared.scale.help"),
                    null,
                    FirstPartyWidgetCatalogue.MinScale,
                    FirstPartyWidgetCatalogue.MaxScale,
                    5
                ),
                .. FirstPartyWidgetCatalogue.MarginSettingKeys.Select(key => MarginField(d, key)),
            ]
            : [];

    // One side's own gap to the source edge; empty keeps the edge distance on that side.
    private static WidgetSettingsField MarginField(FirstPartyWidgetDefinition d, string key) =>
        new(
            key,
            new($"widget.shared.{key}.label"),
            Number,
            Layout,
            DefaultOf(d, key),
            new($"widget.shared.{key}.help"),
            null,
            0,
            2000,
            1
        );

    public IReadOnlyList<WidgetSettingsSchema> GetAll() => _all;

    public WidgetSettingsSchema? GetByKey(string widgetKey) =>
        _byKey.TryGetValue(WidgetKeyAliases.Canonical(widgetKey)!, out WidgetSettingsSchema? schema)
            ? schema
            : null;

    // The fields the widget's own code declares, with the translated words.
    private static IReadOnlyList<WidgetSettingsField> DeclaredFields(
        FirstPartyWidgetDefinition d
    ) =>
        [
            .. FirstPartyWidgetSettings
                .FieldsOf(d.Key)
                .Select(field => FirstPartyWidgetWords.Translate(d, field)),
        ];

    private static object? DefaultOf(FirstPartyWidgetDefinition d, string key) =>
        d.DefaultSettings.TryGetValue(key, out object? value) ? value : null;

    private static WidgetSettingsFieldOption SharedOption(string @namespace, string value) =>
        new(value, new($"widget.option.{@namespace}.{value.Replace('-', '_')}"));
}
