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

using Microsoft.Extensions.Logging;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.DevPlatform.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Platform.Templating;

namespace NomNomzBot.Infrastructure.DevPlatform;

/// <summary>
/// The SDK type emitter (dev-platform.md §1.3, §2, §3.1) — turns the reflected <see cref="IEventCatalog"/> into
/// the per-context <c>nnz.d.ts</c> and event catalog. It only selects the visible tier set for a context and
/// delegates the actual reflection to <see cref="TypeScriptDefinitionWriter"/> / <see cref="JsonSchemaWriter"/>.
/// Pure <c>System.Reflection</c> — no Roslyn. Stateless, so it is registered as a singleton.
/// </summary>
public sealed class SdkTypeEmitter : ISdkTypeEmitter
{
    private readonly IEventCatalog _catalog;
    private readonly ITriggerSampleCatalog? _samples;
    private readonly IReadOnlyList<ICommandAction> _actions;
    private readonly IWidgetEventPayloadRegistry? _widgetEvents;
    private readonly ITemplateHelperRegistry _helpers;
    private readonly ILogger<SdkTypeEmitter>? _logger;

    public SdkTypeEmitter(
        IEventCatalog catalog,
        ITriggerSampleCatalog? samples = null,
        IEnumerable<ICommandAction>? actions = null,
        IWidgetEventPayloadRegistry? widgetEvents = null,
        ITemplateHelperRegistry? helpers = null,
        ILogger<SdkTypeEmitter>? logger = null
    )
    {
        _helpers = helpers ?? TemplateHelperRegistryAggregate.LegacyOnly;
        _widgetEvents = widgetEvents;
        _logger = logger;
        _catalog = catalog;
        _samples = samples;
        _actions = [.. actions ?? []];
    }

    public string EmitTypeScript(SdkContext context) =>
        new TypeScriptDefinitionWriter(
            context,
            null,
            _actions,
            _logger,
            _widgetEvents,
            helpers: _helpers
        ).Build(VisibleFor(context));

    public string EmitWidgetTypeScript(WidgetSettingsSchema settings) =>
        new TypeScriptDefinitionWriter(
            SdkContext.Widget,
            null,
            _actions,
            _logger,
            _widgetEvents,
            settings,
            _helpers
        ).Build(VisibleFor(SdkContext.Widget));

    public Result<string> EmitTypeScript(SdkContext context, string triggerKey) =>
        EmitTypeScript(context, [triggerKey]);

    public Result<string> EmitTypeScript(SdkContext context, IReadOnlyList<string> triggerKeys)
    {
        if (triggerKeys.Count == 0)
            return Result.Failure<string>("No trigger given.", "UNKNOWN_TRIGGER");

        Result<IReadOnlyList<string>> union = UnionKeys(triggerKeys);
        if (union.IsFailure)
            return Result.Failure<string>(union.ErrorMessage, union.ErrorCode);

        return Result.Success(
            new TypeScriptDefinitionWriter(
                context,
                union.Value,
                _actions,
                _logger,
                _widgetEvents,
                helpers: _helpers
            ).Build(VisibleFor(context))
        );
    }

    public Result<string> EmitScriptTypeScript(
        IReadOnlyList<string> triggerKeys,
        WidgetSettingsSchema? settings
    )
    {
        IReadOnlyList<string>? keys = null;
        if (triggerKeys.Count > 0)
        {
            Result<IReadOnlyList<string>> union = UnionKeys(triggerKeys);
            if (union.IsFailure)
                return Result.Failure<string>(union.ErrorMessage, union.ErrorCode);
            keys = union.Value;
        }

        return Result.Success(
            new TypeScriptDefinitionWriter(
                SdkContext.Script,
                keys,
                _actions,
                _logger,
                _widgetEvents,
                settings,
                _helpers
            ).Build(VisibleFor(SdkContext.Script))
        );
    }

    // The sorted union of the variable keys every named trigger sets; one unknown trigger fails the whole list.
    private Result<IReadOnlyList<string>> UnionKeys(IReadOnlyList<string> triggerKeys)
    {
        HashSet<string> union = new(StringComparer.Ordinal);
        foreach (string triggerKey in triggerKeys)
        {
            IReadOnlyList<string>? keys = TriggerVariableKeys(triggerKey);
            if (keys is null)
                return Result.Failure<IReadOnlyList<string>>(
                    $"Unknown trigger '{triggerKey}'.",
                    "UNKNOWN_TRIGGER"
                );
            union.UnionWith(keys);
        }

        return Result.Success<IReadOnlyList<string>>([
            .. union.OrderBy(key => key, StringComparer.Ordinal),
        ]);
    }

    // The keys a trigger always sets: the live chat-command set, or the union over the samples that run the
    // event response. Null when no trigger has that key.
    private IReadOnlyList<string>? TriggerVariableKeys(string triggerKey)
    {
        if (string.Equals(triggerKey, ChatCommandVariableKeys.Trigger, StringComparison.Ordinal))
            return ChatCommandVariableKeys.Keys;

        List<TriggerSample> matching =
        [
            .. (_samples?.List() ?? []).Where(sample =>
                string.Equals(sample.ResponseKey, triggerKey, StringComparison.Ordinal)
            ),
        ];
        if (matching.Count == 0)
            return null;

        return
        [
            .. matching
                .SelectMany(sample => sample.TypeKeys ?? [.. sample.Variables.Keys])
                .Distinct(StringComparer.Ordinal)
                .OrderBy(key => key, StringComparer.Ordinal),
        ];
    }

    public IReadOnlyList<EventCatalogItemDto> EmitEventCatalog(SdkContext context)
    {
        JsonSchemaWriter schema = new(context);
        TranslatedEventSamples translated = TranslatedEventSamples.For(_catalog);
        return
        [
            .. VisibleFor(context)
                .Select(d => new EventCatalogItemDto(
                    d.WireName,
                    d.Visibility.ToString(),
                    schema.BuildPayloadSchema(d.ClrType),
                    translated.SampleFor(d, context)
                        ?? ReflectionSampleGenerator.Generate(d.ClrType, context)
                )),
        ];
    }

    /// <summary>
    /// The events a context may see (dev-platform.md §1.2/§3.1): the widget surface is
    /// <see cref="EventVisibility.Public"/> only; the script surface admits everything up to
    /// <see cref="EventVisibility.Broadcaster"/>. <see cref="EventVisibility.Internal"/> is never emitted.
    /// </summary>
    private IReadOnlyList<EventDescriptor> VisibleFor(SdkContext context) =>
        [
            .. _catalog.Descriptors.Where(d =>
                context == SdkContext.Widget
                    ? d.Visibility == EventVisibility.Public // expression tree
                    : d.Visibility != EventVisibility.Internal
            ),
        ];
}
