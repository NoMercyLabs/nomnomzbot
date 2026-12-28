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

namespace NomNomzBot.Application.Commands.Dtos;

/// <summary>The one description of pipeline steps, for the builder and for the automation API.</summary>
public static class PipelineActionCatalogue
{
    /// <summary>The steps by group, then by name.</summary>
    public static IReadOnlyList<PipelineActionDescriptorDto> Describe(
        IEnumerable<ICommandAction> actions
    ) =>
        [
            .. actions
                .Select(action => new PipelineActionDescriptorDto(
                    action.ActionType,
                    action.Category,
                    action.Description,
                    [.. action.Fields.Select(Describe)]
                ))
                .OrderBy(step => step.Category.Key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(step => step.Type, StringComparer.OrdinalIgnoreCase),
        ];

    private static PipelineActionFieldDto Describe(PipelineActionFieldDescriptor field) =>
        new(
            field.Name,
            field.Kind.ToWireName(),
            field.Required,
            field.Repeatable,
            field.Options,
            field.Description,
            field.Templated,
            field.DeclaresVariable,
            field.DeclaredVariableDefault,
            field.MaxItems,
            field.Group,
            field.Placeholder,
            field.Kind.IsResourcePicker() switch
            {
                true => field.Kind.ToWireName(),
                false => null,
            }
        );
}
