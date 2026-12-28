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

using System.Reflection;
using FluentAssertions;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.MediaShare.Dtos;
using NomNomzBot.Application.Raids;
using NomNomzBot.Application.Widgets.Dtos;

namespace NomNomzBot.Infrastructure.Tests.Localization;

/// <summary>
/// S-SCHEMA-I18N-b(a)'s structural half of the drift guard: a bare <c>string</c> property added to
/// <see cref="WidgetSettingsField"/> or <see cref="WidgetSettingsFieldOption"/> in the future — the exact way
/// <c>Label</c>/<c>Group</c>/<c>Label</c> (option) shipped as hardcoded English before this slice — fails the
/// build here, structurally, instead of shipping silently as an un-schematised English literal. Unlike
/// <see cref="SchemaLocalizationManifestTests"/> (which walks the REAL schema VALUES this class produces), this
/// test walks the DTO SHAPE via reflection: every <c>string</c>-typed property is either on the machine-value
/// allow-list (wire values compared/stored, never shown — <c>Key</c>, <c>Type</c>, <c>Value</c>) or it must be a
/// <see cref="LocalizedText"/>. A property this test cannot classify FAILS LOUD by design — the allow-list is the
/// only escape hatch, and adding to it is a deliberate, reviewable act.
///
/// The swept SET is discovered, not listed (see <see cref="SweptTypes"/>): every DTO the backend hands out from a
/// hardcoded static catalogue is swept automatically. It used to be the hand-maintained
/// <see cref="MachineStringPropertiesByType"/> key set alone — which is precisely why
/// <see cref="EventResponsePresetDto"/> shipped English chat sentences inline in C# without this guard noticing:
/// the DTO was never registered, so it was never looked at.
///
/// <see cref="WidgetSettingsSchema.Name"/> is deliberately NOT swept here: it is the catalogue's seeded widget
/// display name (<c>FirstPartyWidgetDefinition.Name</c>, shared with <c>FirstPartyWidgetCatalogueSeeder</c>) —
/// per-tenant editable row data, not a schema-authoring literal, and the dashboard settings form does not
/// currently render it (it shows the tenant's own widget name instead). Tracked separately, not this slice.
/// </summary>
public sealed class SchemaDtoStringShapeTests
{
    // Wire/machine values: stored, compared, or used as a routing/selector key — never rendered to a human as
    // display text. Every other `string`-typed property on a swept type must be a LocalizedText.
    private static readonly IReadOnlyDictionary<
        Type,
        IReadOnlyCollection<string>
    > MachineStringPropertiesByType = new Dictionary<Type, IReadOnlyCollection<string>>
    {
        [typeof(WidgetSettingsField)] = new HashSet<string>
        {
            nameof(WidgetSettingsField.Key),
            nameof(WidgetSettingsField.Type),
            // Names a pipeline resource-picker kind the dashboard switches on, never rendered.
            nameof(WidgetSettingsField.Picker),
            // The setting key and value that decide whether the field shows (the Drop Game type), never rendered.
            nameof(WidgetSettingsField.ShowWhenKey),
            nameof(WidgetSettingsField.ShowWhenValue),
        },
        // The live media-share player state: `State` is the wire state the overlay and dashboard switch on;
        // Title, SharerName and ThumbnailUrl are the viewer's submission as the media source returned it, runtime
        // data and not developer-authored prose.
        [typeof(MediaPlayerStateDto)] = new HashSet<string>
        {
            nameof(MediaPlayerStateDto.State),
            nameof(MediaPlayerStateDto.Title),
            nameof(MediaPlayerStateDto.SharerName),
            nameof(MediaPlayerStateDto.ThumbnailUrl),
        },
        // Found by the sweep through its static `Active` instance, but not a catalogue: `Reason` is the runtime
        // result of a feature probe, handed to the invocation outcome like every other run result.
        [typeof(FeatureAreaStatus)] = new HashSet<string> { nameof(FeatureAreaStatus.Reason) },
        [typeof(WidgetSettingsFieldOption)] = new HashSet<string>
        {
            nameof(WidgetSettingsFieldOption.Value),
        },
        [typeof(PipelineActionFieldDto)] = new HashSet<string>
        {
            nameof(PipelineActionFieldDto.Name),
            nameof(PipelineActionFieldDto.Kind),
            nameof(PipelineActionFieldDto.DeclaredVariableDefault),
            // "placement" or "more": it decides where the form puts the field, never rendered.
            nameof(PipelineActionFieldDto.Group),
            // The name a device asks the choices by, never rendered.
            nameof(PipelineActionFieldDto.OptionsFrom),
        },
        // PipelineActionDescriptorDto.Category/Description are LocalizedText (S-SCHEMA-I18N-d, sourced from
        // ICommandAction.Category/Description) — only the machine routing key `Type` is a bare string here.
        [typeof(PipelineActionDescriptorDto)] = new HashSet<string>
        {
            nameof(PipelineActionDescriptorDto.Type),
        },
        // The event-response preset catalog: `EventType` is the wire/routing key both sides match on; the
        // default template it publishes is a LocalizedText key (it used to be an English sentence — the exact
        // bug the DISCOVERY widening below now catches structurally).
        [typeof(EventResponsePresetDto)] = new HashSet<string>
        {
            nameof(EventResponsePresetDto.EventType),
        },
        // Per-channel raid rules: the label is text the channel owner types into their own rules (empty in
        // RaidScoringRules.Neutral, the only code-authored instance), so nothing developer-written is rendered.
        [typeof(RaidScoringRules)] = new HashSet<string>
        {
            nameof(RaidScoringRules.OtherCategoryLabel),
        },
        // The recency note after the last step is text the channel owner types into their own rules (empty in
        // RaidScoringRules.Neutral), so nothing developer-written is rendered.
        [typeof(RaidRecencyRules)] = new HashSet<string> { nameof(RaidRecencyRules.OlderNote) },
        // Template helper registry: `Key`/`Prefix` are the placeholder text the resolver matches on, not prose.
        [typeof(TemplateHelperEntry)] = new HashSet<string>
        {
            nameof(TemplateHelperEntry.Key),
            nameof(TemplateHelperEntry.Prefix),
            // Sample is an example data value shown beside the helper, never translated prose.
            nameof(TemplateHelperEntry.Sample),
            // Source is the provider's fetch-group id (one fetch per group per render), never shown to a user.
            nameof(TemplateHelperEntry.Source),
            // SeedKey is the literal seed variable an event preset lists for this row, never shown to a user.
            nameof(TemplateHelperEntry.SeedKey),
        },
    };

    [Theory]
    [MemberData(nameof(SweptTypes))]
    public void Every_human_facing_string_property_is_a_localized_text_key(Type sweptType)
    {
        IReadOnlyCollection<string> machineProperties = MachineStringPropertiesByType.TryGetValue(
            sweptType,
            out IReadOnlyCollection<string>? declared
        ) switch
        {
            true => declared,
            false => [],
        };

        List<string> bareStringProperties =
        [
            .. sweptType
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(property => property.PropertyType == typeof(string))
                .Select(property => property.Name)
                .Where(name => !machineProperties.Contains(name)),
        ];

        bareStringProperties
            .Should()
            .BeEmpty(
                $"'{sweptType.Name}' has bare string propert{(bareStringProperties.Count == 1 ? "y" : "ies")} "
                    + $"[{string.Join(", ", bareStringProperties)}] that render to a human — either wrap "
                    + $"{(bareStringProperties.Count == 1 ? "it" : "them")} in {nameof(LocalizedText)}, or, if it "
                    + $"is genuinely a machine value never shown to a user, add it to {nameof(MachineStringPropertiesByType)}"
                    + $" for '{sweptType.Name}' in this test — never leave a rendered string un-schematised."
            );
    }

    /// <summary>
    /// The sweep set is OPT-OUT, not opt-in — that is the whole fix. It is the explicit
    /// <see cref="MachineStringPropertiesByType"/> keys UNION every type the backend hands out from a
    /// hardcoded STATIC CATALOG in the Application assembly (a <c>public static</c> property whose value is a
    /// code-authored instance or collection of Application types). Those are exactly the objects whose string
    /// values are written by a developer in C# rather than typed by a tenant, so every human-facing string on
    /// them must be a translation key. A new static catalog DTO is swept the moment it exists; nobody has to
    /// remember to register it here.
    /// </summary>
    public static TheoryData<Type> SweptTypes() =>
        [
            .. MachineStringPropertiesByType
                .Keys.Concat(StaticCatalogueTypes())
                .Distinct()
                .OrderBy(type => type.FullName, StringComparer.Ordinal),
        ];

    private static IEnumerable<Type> StaticCatalogueTypes()
    {
        Assembly application = typeof(LocalizedText).Assembly;

        return application
            .GetTypes()
            .Where(type => type is { IsClass: true, IsPublic: true })
            .SelectMany(type =>
                type.GetProperties(BindingFlags.Public | BindingFlags.Static)
                    .Select(property => property.PropertyType)
            )
            .Select(ElementTypeOf)
            .OfType<Type>()
            .Where(type =>
                type.Assembly == application && type is { IsClass: true, IsPublic: true }
            )
            .Where(type =>
                type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Any(property => property.PropertyType == typeof(string))
            )
            .Distinct();
    }

    /// <summary>The DTO a static catalogue property exposes: the element type of a sequence, or the type itself.</summary>
    private static Type? ElementTypeOf(Type propertyType)
    {
        if (propertyType == typeof(string) || propertyType.IsPrimitive)
            return null;

        if (propertyType.IsGenericType)
        {
            Type[] arguments = propertyType.GetGenericArguments();
            return arguments.Length == 1 ? arguments[0] : null;
        }

        return propertyType.IsArray ? propertyType.GetElementType() : propertyType;
    }
}
