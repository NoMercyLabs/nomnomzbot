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
using NomNomzBot.Domain.Commands.Entities;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Builds the wire-shape pipeline graph (<c>steps[].action</c> / <c>steps[].condition</c>) from normalized
/// <see cref="PipelineStep"/> rows — the same shape <see cref="PipelineDefinition"/> reads back. The
/// <see cref="Pipeline.GraphJsonCache"/> column is only a performance cache regenerated from these rows at
/// write time; the rows themselves are the execution truth. Shared by <c>PipelineService</c> (the editor's
/// GET fallback) and <c>ChannelRegistry</c> (the chat hot-path loader) so both read the SAME reconstruction
/// instead of one trusting a cache column that can silently drift from the rows it was built from.
/// </summary>
public static class PipelineGraphBuilder
{
    public static JsonElement BuildGraph(IReadOnlyList<PipelineStep> steps)
    {
        List<object> stepNodes = [];
        foreach (PipelineStep step in steps)
        {
            JsonElement actionJson;
            try
            {
                using JsonDocument doc = JsonDocument.Parse(step.ConfigJson);
                Dictionary<string, JsonElement> actionFields = doc
                    .RootElement.EnumerateObject()
                    .Where(prop =>
                        !string.Equals(prop.Name, "type", StringComparison.OrdinalIgnoreCase)
                    )
                    .ToDictionary(prop => prop.Name, prop => prop.Value.Clone());
                actionFields["type"] = JsonSerializer.SerializeToElement(step.ActionType);
                actionJson = JsonSerializer.SerializeToElement(actionFields);
            }
            catch (JsonException)
            {
                actionJson = JsonSerializer.SerializeToElement(new { type = step.ActionType });
            }

            PipelineStepCondition? firstCondition = step
                .Conditions.OrderBy(c => c.Order)
                .FirstOrDefault();

            object? conditionNode = (firstCondition is null) switch
            {
                true => null,
                false => new
                {
                    type = firstCondition.ConditionType,
                    @operator = firstCondition.Operator ?? "eq",
                    left = firstCondition.LeftOperand ?? string.Empty,
                    right = firstCondition.RightOperand ?? string.Empty,
                    negate = firstCondition.Negate,
                },
            };

            JsonElement? blockConfigNode = null;
            if (!string.IsNullOrEmpty(step.BlockConfigJson))
            {
                try
                {
                    using JsonDocument blockDoc = JsonDocument.Parse(step.BlockConfigJson);
                    blockConfigNode = blockDoc.RootElement.Clone();
                }
                catch (JsonException)
                {
                    blockConfigNode = null;
                }
            }

            stepNodes.Add(
                new
                {
                    id = step.Id.ToString(),
                    parent_step_id = step.ParentStepId?.ToString(),
                    branch = step.Branch,
                    block_kind = step.BlockKind,
                    block_config = blockConfigNode,
                    order = step.Order,
                    action = actionJson,
                    condition = conditionNode,
                    continue_on_error = step.ContinueOnError,
                    stop_on_match = step.StopOnMatch,
                }
            );
        }

        return JsonSerializer.SerializeToElement(new { steps = stepNodes });
    }

    public static string BuildGraphJson(IReadOnlyList<PipelineStep> steps) =>
        JsonSerializer.Serialize(BuildGraph(steps));
}
