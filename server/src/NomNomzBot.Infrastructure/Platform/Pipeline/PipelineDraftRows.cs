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

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Domain.Commands.Entities;

namespace NomNomzBot.Infrastructure.Platform.Pipeline;

/// <summary>
/// Turns an unsaved graph (the draft a person is editing) into the in-memory <see cref="PipelineStep"/> rows the
/// tree walker runs, so a draft with blocks runs through the same engine path as a saved tree pipeline. The rows
/// are never added to a database context. A step id that is a GUID is kept, so the run trace names each step by
/// the id the client sent; any other id gets a stable one derived from it. Mirrors how a save maps the graph to rows.
/// </summary>
internal static class PipelineDraftRows
{
    private const string WaitForEventActionType = "wait_for_event";

    /// <summary>True when any step is a block, sits inside one, or waits for an event: only the tree walker runs
    /// blocks, and only it can pause a run and resume it later.</summary>
    public static bool NeedsTreeWalker(PipelineDefinition definition) =>
        definition.Steps.Any(step =>
            !string.IsNullOrEmpty(step.BlockKind)
            || !string.IsNullOrEmpty(step.ParentStepId)
            || step.Action.Type == WaitForEventActionType
        );

    public static List<PipelineStep> Build(PipelineDefinition definition, Guid broadcasterId)
    {
        Guid pipelineId = Guid.NewGuid();
        Guid[] ids = [.. definition.Steps.Select((step, index) => ResolveId(step.Id, index))];
        Dictionary<string, Guid> idMap = new(StringComparer.Ordinal);
        for (int i = 0; i < definition.Steps.Count; i++)
        {
            if (!string.IsNullOrEmpty(definition.Steps[i].Id))
                idMap[definition.Steps[i].Id!] = ids[i];
        }

        List<PipelineStep> rows = [];
        for (int i = 0; i < definition.Steps.Count; i++)
        {
            PipelineStepDefinition stepDef = definition.Steps[i];
            Guid? parentStepId =
                !string.IsNullOrEmpty(stepDef.ParentStepId)
                && idMap.TryGetValue(stepDef.ParentStepId!, out Guid mappedParentId)
                    ? mappedParentId
                    : null;

            rows.Add(
                new()
                {
                    Id = ids[i],
                    PipelineId = pipelineId,
                    BroadcasterId = broadcasterId,
                    ParentStepId = parentStepId,
                    Branch = stepDef.Branch,
                    BlockKind = stepDef.BlockKind,
                    BlockConfigJson = stepDef.BlockConfig?.GetRawText(),
                    Order = stepDef.Order ?? i,
                    ContinueOnError = stepDef.ContinueOnError,
                    StopOnMatch = stepDef is { StopOnMatch: true, Condition: not null },
                    ActionType = stepDef.Action.Type,
                    ConfigJson = JsonSerializer.Serialize(
                        stepDef.Action.Parameters ?? new Dictionary<string, JsonElement>()
                    ),
                    IsEnabled = true,
                    Conditions = ToConditions(stepDef.Condition, ids[i], broadcasterId),
                }
            );
        }

        return rows;
    }

    /// <summary>A GUID id is kept; any other id maps to the same GUID on every build, so a paused run rebuilt
    /// from its stored graph finds the step it paused at.</summary>
    private static Guid ResolveId(string? clientId, int index) =>
        Guid.TryParse(clientId, out Guid parsed) switch
        {
            true => parsed,
            false => StableId(clientId ?? $"#{index}"),
        };

    private static Guid StableId(string key)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return new(hash.AsSpan(0, 16));
    }

    private static List<PipelineStepCondition> ToConditions(
        ConditionDefinition? condition,
        Guid stepId,
        Guid broadcasterId
    ) =>
        (condition is null) switch
        {
            true => [],
            false => [PipelineConditionRows.ToRow(condition, stepId, broadcasterId)],
        };
}
