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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Commands.Entities;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>Reads the steps of a pipeline from each form they are saved or sent in.</summary>
internal static class SavedSteps
{
    /// <summary>The steps of a pipeline graph as it travels in a request or sits in the cache column.</summary>
    public static IReadOnlyList<ActionDefinition> OfGraph(object? graph)
    {
        try
        {
            PipelineDefinition? definition = graph switch
            {
                null => null,
                string text => JsonSerializer.Deserialize<PipelineDefinition>(text),
                _ => JsonSerializer.SerializeToElement(graph).Deserialize<PipelineDefinition>(),
            };
            return [.. (definition?.Steps ?? []).Select(step => step.Action)];
        }
        catch (JsonException)
        {
            return []; // the save itself refuses a graph it cannot read
        }
    }

    public static ActionDefinition OfRow(PipelineStep row) => Of(row.ActionType, row.ConfigJson);

    /// <summary>One action with its stored settings; settings that cannot be read leave only the type.</summary>
    public static ActionDefinition Of(string type, string? settings)
    {
        ActionDefinition step = new() { Type = type };
        if (string.IsNullOrWhiteSpace(settings))
            return step;
        try
        {
            step.Parameters = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(settings);
        }
        catch (JsonException)
        {
            return step;
        }
        return step;
    }
}
