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
/// Every pipeline action, read from the production registrations of <see cref="ICommandAction"/>. The second
/// method scans the product assemblies for concrete implementers.
/// </summary>
public static class ActionSurfaceExtractor
{
    public static RawList Extract()
    {
        List<Type> registered = CapabilityContainer.RegisteredImplementationsOf(
            typeof(ICommandAction)
        );
        List<object> entries =
        [
            .. registered.Select<Type, object>(type =>
            {
                ICommandAction action = CapabilityContainer.Create<ICommandAction>(type);
                return new
                {
                    Name = action.ActionType,
                    Kind = "do",
                    Source = type.FullName,
                    Category = action.Category.Key,
                    Description = action.Description.Key,
                    action.ResolvesOwnTemplates,
                    Fields = action
                        .Fields.Select(f => new
                        {
                            f.Name,
                            Kind = f.Kind.ToString(),
                            f.Required,
                            f.Repeatable,
                            f.Templated,
                            Options = f.Options,
                            Description = f.Description?.Key,
                            f.DeclaresVariable,
                            f.DeclaredVariableDefault,
                            f.MaxItems,
                        })
                        .ToList(),
                    DefaultValues = "not modeled: a field descriptor has no default value",
                };
            }),
        ];

        List<Type> scanned = CapabilityContainer.ConcreteTypesOf(typeof(ICommandAction));
        List<string> unregistered =
        [
            .. scanned.Except(registered).Select(t => t.Name).Order(StringComparer.Ordinal),
        ];
        string explanation = (unregistered.Count == 0) switch
        {
            true => string.Empty,
            false =>
                $"scan finds {scanned.Count}, registrations name {registered.Count}; not registered by type: {string.Join(", ", unregistered)}.",
        };
        return new(
            "actions.json",
            "actions",
            entries,
            "reflection: concrete ICommandAction types of the 4 product assemblies",
            scanned.Count,
            explanation
        );
    }
}
