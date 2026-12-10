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
using System.Text;
using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Application.DevPlatform.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Platform.Templating;

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// Reflects a set of visible <see cref="EventDescriptor"/>s into the generated <c>nnz.d.ts</c> (dev-platform.md
/// §2.1): one <c>interface</c> per event payload and per nested value object, plus the <c>NnzEventMap</c>. The
/// context's fixed globals come from <see cref="SdkRuntimeSurface"/> — the script sandbox's <c>bot</c>/<c>NomNomz</c>,
/// or the widget page's <c>NomNomz</c>/<c>WIDGET_*</c>. One instance builds one context's output; it is not reused.
/// </summary>
internal sealed class TypeScriptDefinitionWriter
{
    private readonly SdkContext _context;
    private readonly IReadOnlyList<string>? _triggerKeys;
    private readonly IReadOnlyList<ICommandAction> _actions;
    private readonly Dictionary<Type, string> _interfaceNames = new();
    private readonly HashSet<string> _usedNames = new(StringComparer.Ordinal);
    private readonly List<Type> _objectTypes = [];
    private readonly Dictionary<Type, List<string>> _propertyLines = new();
    private readonly Queue<Type> _pending = new();
    private readonly ILogger? _logger;
    private readonly IWidgetEventPayloadRegistry? _widgetEvents;
    private readonly WidgetSettingsSchema? _widgetSettings;
    private readonly ITemplateHelperRegistry _helpers;

    public TypeScriptDefinitionWriter(
        SdkContext context,
        IReadOnlyList<string>? triggerKeys = null,
        IReadOnlyList<ICommandAction>? actions = null,
        ILogger? logger = null,
        IWidgetEventPayloadRegistry? widgetEvents = null,
        WidgetSettingsSchema? widgetSettings = null,
        ITemplateHelperRegistry? helpers = null
    )
    {
        _helpers = helpers ?? TemplateHelperRegistryAggregate.LegacyOnly;
        _widgetSettings = widgetSettings;
        _widgetEvents = context == SdkContext.Widget ? widgetEvents : null;
        _logger = logger;
        _context = context;
        _triggerKeys = triggerKeys;
        _actions = actions ?? [];
    }

    public string Build(IReadOnlyList<EventDescriptor> events)
    {
        // Seed the queue with every event payload type (already ordered by wire name), then drain — walking a
        // property's type registers any nested value object, so the queue discovers the whole reachable graph.
        foreach (EventDescriptor descriptor in events)
            RegisterObject(descriptor.ClrType);

        // The widget's own event payloads (the broadcasters' records), so NomNomz.on(...) hands out real members.
        if (_widgetEvents is not null)
        {
            foreach (WidgetEventPayloadEntry entry in _widgetEvents.Events)
            {
                if (entry.PayloadType is not null)
                    RegisterObject(entry.PayloadType);
                foreach (Type variant in entry.Variants ?? [])
                    RegisterObject(variant);
            }
            RegisterObject(_widgetEvents.CustomEventPayloadType);
        }

        while (_pending.Count > 0)
        {
            Type type = _pending.Dequeue();
            List<string> lines = [];
            foreach (PropertyInfo property in SdkReflection.ExposedProperties(type, _context))
            {
                string name = SdkReflection.JsonName(property);
                bool nullable = SdkReflection.IsNullable(property);
                string tsType = property.GetCustomAttribute<WireLiteralAttribute>() switch
                {
                    { } literal => string.Join(" | ", literal.Values.Select(v => $"'{v}'")),
                    _ => TsType(property.PropertyType, nullable),
                };
                string? doc = SummaryOf(property.DeclaringType, r => r.PropertySummary(property));
                if (doc is not null)
                    lines.Add($"  /** {doc} */");
                lines.Add($"  {name}{(nullable ? "?" : string.Empty)}: {tsType};");
            }
            _propertyLines[type] = lines;
        }

        return Render(events);
    }

    private string Render(IReadOnlyList<EventDescriptor> events)
    {
        StringBuilder sb = new();
        sb.AppendLine(
            "// nnz.d.ts — generated from the NomNomzBot Event Catalog (dev-platform.md §2). DO NOT EDIT."
        );
        sb.AppendLine($"// context: {_context.ToString().ToLowerInvariant()}");
        sb.AppendLine("// SPDX-License-Identifier: PolyForm-Noncommercial-1.0.0");
        sb.AppendLine();

        foreach (Type type in _objectTypes)
        {
            string? doc = SummaryOf(type, r => r.TypeSummary(type));
            if (doc is not null)
                sb.AppendLine($"/** {doc} */");
            sb.AppendLine($"interface {_interfaceNames[type]} {{");
            foreach (string line in _propertyLines[type])
                sb.AppendLine(line);
            sb.AppendLine("}");
            sb.AppendLine();
        }

        // The fixed NomNomz.api.* payload interfaces — authored, not reflected (dev-platform.md §3.1), and script-only
        // because a widget page has no capability broker to return them.
        if (_context == SdkContext.Script)
        {
            sb.AppendLine(SdkRuntimeSurface.ScriptApiInterfaces());
            sb.AppendLine();
        }

        // Both contexts read stream metrics (widget data.streamStats, script api.stats.stream).
        sb.AppendLine(StreamMetricTypeScript.Write());

        // Both contexts render templates, so both get the registry's helper names and one-line descriptions.
        sb.AppendLine(TemplateHelperTypeScript.Write(_helpers));

        // A script has no event bus, so only the widget page gets the event map.
        if (_context == SdkContext.Widget)
        {
            sb.AppendLine("interface NnzEventMap {");
            foreach (EventDescriptor descriptor in events)
                sb.AppendLine($"  '{descriptor.WireName}': {_interfaceNames[descriptor.ClrType]};");
            sb.AppendLine("}");
            sb.AppendLine();
        }

        sb.AppendLine(SdkRuntimeSurface.JsonValueTypes());

        // Both contexts reach the same pipeline actions through invoke(), so both get the typed parameter map.
        sb.AppendLine(ActionParamsTypeWriter.Write(_actions));

        string? customPayloadName = RenderWidgetEventMap(sb);
        string settingsType = "Record<string, NnzOpenSettingValue>";
        if (_widgetSettings is not null)
        {
            bool isScript = _context == SdkContext.Script;
            settingsType = isScript switch
            {
                true => WidgetSettingsTypeWriter.ScriptInterfaceName,
                false => WidgetSettingsTypeWriter.InterfaceName,
            };
            sb.AppendLine(
                WidgetSettingsTypeWriter.Write(
                    _widgetSettings,
                    settingsType,
                    isScript ? "script" : "widget"
                )
            );
        }
        else if (_context == SdkContext.Widget)
        {
            // A widget with no schema (a clone carries no gallery link and no settings.json) still imports the
            // name from its own SDK types, so the name must resolve to the open record.
            sb.AppendLine(WidgetSettingsTypeWriter.WriteOpen());
        }
        sb.AppendLine(
            (_context == SdkContext.Script) switch
            {
                true => SdkRuntimeSurface.ScriptGlobals(_triggerKeys, settingsType),
                false => SdkRuntimeSurface.WidgetGlobals(customPayloadName, settingsType),
            }
        );

        return sb.ToString();
    }

    // Writes NnzWidgetEventMap (event name -> payload interface) and the onAny union; returns the custom-event
    // payload interface name WidgetGlobals needs, or null when no registry is wired.
    private string? RenderWidgetEventMap(StringBuilder sb)
    {
        if (_widgetEvents is null)
            return null;

        sb.AppendLine(
            "/** Every event a widget can receive, by the name it passes to NomNomz.on(...). */"
        );
        sb.AppendLine("interface NnzWidgetEventMap {");
        foreach (WidgetEventPayloadEntry entry in _widgetEvents.Events)
            sb.AppendLine($"  '{entry.Name}': {WidgetPayloadName(entry)};");
        sb.AppendLine("}");
        sb.AppendLine();

        string customName = _interfaceNames[_widgetEvents.CustomEventPayloadType];
        sb.AppendLine(
            "/** The arguments of an onAny handler: the event name, and the payload that name carries. */"
        );
        sb.AppendLine("type NnzWidgetAnyEvent =");
        foreach (WidgetEventPayloadEntry entry in _widgetEvents.Events)
            sb.AppendLine($"  | [eventType: '{entry.Name}', data: {WidgetPayloadName(entry)}]");
        sb.AppendLine($"  | [eventType: `custom.${{string}}`, data: {customName}];");
        sb.AppendLine();

        return customName;
    }

    private string WidgetPayloadName(WidgetEventPayloadEntry entry)
    {
        if (entry.Variants is { Count: > 0 } variants)
            return string.Join(" | ", variants.Select(v => _interfaceNames[v]));
        return (entry.PayloadType is null) switch
        {
            true => "Record<string, NnzJsonValue>",
            false => _interfaceNames[entry.PayloadType],
        };
    }

    private string? SummaryOf(Type? owner, Func<XmlDocSummaryReader, string?> read)
    {
        if (owner is null)
            return null;
        XmlDocSummaryReader? reader = XmlDocSummaryReader.ForAssembly(owner.Assembly, _logger);
        return reader is null ? null : read(reader);
    }

    private string TsType(Type type, bool nullable)
    {
        SdkReflection.ClassifiedType classified = SdkReflection.Classify(type);
        string core = classified.Category switch
        {
            SdkReflection.TypeCategory.StringLike => "string",
            SdkReflection.TypeCategory.IntegerLike or SdkReflection.TypeCategory.NumberLike =>
                "number",
            SdkReflection.TypeCategory.BoolLike => "boolean",
            SdkReflection.TypeCategory.Enum => EnumUnion(classified.Underlying, nullable),
            SdkReflection.TypeCategory.Collection => $"{TsType(classified.ElementType!, false)}[]",
            SdkReflection.TypeCategory.Dictionary =>
                $"Record<string, {TsType(classified.DictValueType!, false)}>",
            SdkReflection.TypeCategory.Object => RegisterObject(classified.Underlying),
            _ => "NnzJsonValue",
        };

        // The enum union already wraps itself for nullability; every other core is a single token.
        if (classified.Category == SdkReflection.TypeCategory.Enum)
            return core;
        return nullable ? $"{core} | null" : core;
    }

    private static string EnumUnion(Type enumType, bool nullable)
    {
        string union = string.Join(" | ", Enum.GetNames(enumType).Select(n => $"'{n}'"));
        if (union.Length == 0)
            union = "string";
        return nullable ? $"({union}) | null" : union;
    }

    private string RegisterObject(Type type)
    {
        if (_interfaceNames.TryGetValue(type, out string? existing))
            return existing;

        string name = UniqueName(type);
        _interfaceNames[type] = name;
        _objectTypes.Add(type);
        _pending.Enqueue(type);
        return name;
    }

    private string UniqueName(Type type)
    {
        string bare = type.Name;
        if (bare.EndsWith("Event", StringComparison.Ordinal) && bare.Length > "Event".Length)
            bare = bare[..^"Event".Length];

        string baseName = $"Nnz{bare}";
        string candidate = baseName;
        int suffix = 2;
        while (!_usedNames.Add(candidate))
        {
            candidate = $"{baseName}{suffix}";
            suffix++;
        }
        return candidate;
    }
}
