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

using NomNomzBot.Application.Abstractions.Pipeline;

namespace NomNomzBot.Api.Tests.Capability;

/// <summary>
/// Pipeline conditions from the real <see cref="ICommandCondition"/> registrations. Triggers have NO registry:
/// <c>PipelineTrigger.Kind</c> is a free string. For triggers the list names the types that carry the word
/// "Trigger" and the types whose constructor takes <see cref="IPipelineEngine"/> (the callers that start a run).
/// </summary>
public static class ConditionTriggerExtractor
{
    public static RawList Extract()
    {
        List<Type> registered = CapabilityContainer.RegisteredImplementationsOf(
            typeof(ICommandCondition)
        );
        List<object> entries =
        [
            .. registered.Select<Type, object>(type => new
            {
                Name = CapabilityContainer.Create<ICommandCondition>(type).ConditionType,
                Kind = "condition",
                Source = type.FullName,
                Part = "condition",
            }),
        ];

        List<Type> allTypes =
        [
            .. CapabilityContainer.ProductAssemblies.SelectMany(a => a.GetTypes()),
        ];
        List<Type> triggerTypes =
        [
            .. allTypes
                .Where(t =>
                    t.Name.Contains("Trigger", StringComparison.Ordinal)
                    && !t.IsNested
                    && !t.Name.StartsWith('<')
                )
                .OrderBy(t => t.FullName, StringComparer.Ordinal),
        ];
        entries.AddRange(
            triggerTypes.Select<Type, object>(t => new
            {
                Name = t.Name,
                Kind = "trigger-type",
                Source = t.FullName,
                Part = "trigger",
            })
        );

        List<Type> callers =
        [
            .. allTypes
                .Where(t => t is { IsClass: true, IsAbstract: false } && !t.IsNested)
                .Where(t =>
                    t.GetConstructors()
                        .Any(c =>
                            c.GetParameters().Any(p => p.ParameterType == typeof(IPipelineEngine))
                        )
                )
                .OrderBy(t => t.FullName, StringComparer.Ordinal),
        ];
        entries.AddRange(
            callers.Select<Type, object>(t => new
            {
                Name = t.Name,
                Kind = "trigger-caller",
                Source = t.FullName,
                Part = "trigger",
            })
        );

        List<Type> scannedConditions = CapabilityContainer.ConcreteTypesOf(
            typeof(ICommandCondition)
        );
        int secondCount = scannedConditions.Count + triggerTypes.Count + callers.Count;
        string explanation =
            $"conditions: registrations {registered.Count}, scan {scannedConditions.Count}. "
            + $"triggers: no trigger registry exists (search: types named *Trigger*, constructors taking IPipelineEngine); "
            + $"{triggerTypes.Count} trigger-named types and {callers.Count} engine callers listed. "
            + "Trigger kinds are free strings (command, event, timer, manual, webhook, ...) and cannot be listed by reflection.";
        return new(
            "conditions-triggers.json",
            "conditions-triggers",
            entries,
            "reflection: ICommandCondition scan + type-name search + IPipelineEngine constructor search",
            secondCount,
            explanation
        );
    }
}
