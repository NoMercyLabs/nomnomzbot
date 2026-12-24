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
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Obs.PipelineActions;
using PipelineEntity = NomNomzBot.Domain.Commands.Entities.Pipeline;

namespace NomNomzBot.Infrastructure.Obs;

/// <summary>A broadcast step was reached; <paramref name="Pipeline"/> names the pipeline that holds it.</summary>
internal sealed record BroadcastStepFound(string? Pipeline);

/// <summary>
/// One search through the pipelines and commands of a channel for a step that can start, stop or pause the stream
/// or a recording. It follows <c>run_pipeline</c>, <c>schedule_pipeline</c> and command targets, each once, so a
/// loop ends. A script (<c>run_code</c>) is not read.
/// </summary>
internal sealed class BroadcastSearch(
    IReadOnlyList<PipelineEntity> pipelines,
    ILookup<Guid, PipelineStep> rows,
    IReadOnlyList<Command> commands
)
{
    private readonly HashSet<Guid> _visited = [];

    public BroadcastStepFound? Target(BindingTarget? target) =>
        target?.Kind switch
        {
            BindingTargetKind.Pipeline when OwnedIdCodec.TryDecode(target.Id, out Guid id) =>
                InPipeline(pipelines.FirstOrDefault(pipeline => pipeline.Id == id)),
            BindingTargetKind.Command when OwnedIdCodec.TryDecode(target.Id, out Guid id) =>
                InCommand(commands.FirstOrDefault(command => command.Id == id)),
            BindingTargetKind.Action when target.ActionType is { } type => Steps(
                [new() { Type = type, Parameters = target.Params?.ToDictionary() }],
                holder: null
            ),
            _ => null,
        };

    /// <summary>Searches steps; <paramref name="holder"/> is the name of the pipeline they are in.</summary>
    public BroadcastStepFound? Steps(IReadOnlyList<ActionDefinition> steps, string? holder) =>
        steps.Any(ObsBroadcastSteps.NeedsRight) switch
        {
            true => new(holder),
            false => steps
                .Select(step => Next(step, holder))
                .FirstOrDefault(found => found is not null),
        };

    // The engine finds an action by its type without looking at capitals, so this does too.
    private BroadcastStepFound? Next(ActionDefinition step, string? holder) =>
        step.Type.ToLowerInvariant() switch
        {
            "run_pipeline" => Target(new(BindingTargetKind.Pipeline, step.GetString("pipeline"))),
            "schedule_pipeline" => Scheduled(step, holder),
            _ => null,
        };

    // schedule_pipeline names its pipeline or command, as ScheduledPipelineService looks them up.
    private BroadcastStepFound? Scheduled(ActionDefinition step, string? holder)
    {
        if (step.GetString("command") is { } command && !string.IsNullOrWhiteSpace(command))
        {
            string wanted = command.Trim().TrimStart('!').ToLowerInvariant();
            return InCommand(commands.FirstOrDefault(known => known.NameNormalized == wanted));
        }
        if (step.GetString("action_type") is { } type && !string.IsNullOrWhiteSpace(type))
            return Steps([new() { Type = type.Trim(), Parameters = ActionParams(step) }], holder);

        string? name = step.GetString("pipeline")?.Trim();
        // Names are not unique, so every pipeline with this name counts.
        return pipelines
            .Where(known => string.Equals(known.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(InPipeline)
            .FirstOrDefault(found => found is not null);
    }

    private static Dictionary<string, JsonElement> ActionParams(ActionDefinition step) =>
        step.Parameters?.GetValueOrDefault("action_params") switch
        {
            { ValueKind: JsonValueKind.Object } fields => fields
                .EnumerateObject()
                .ToDictionary(field => field.Name, field => field.Value),
            _ => [],
        };

    private BroadcastStepFound? InCommand(Command? command)
    {
        if (command is null || !_visited.Add(command.Id))
            return null;
        return Target(command.GetBindingTarget());
    }

    private BroadcastStepFound? InPipeline(PipelineEntity? pipeline)
    {
        if (pipeline is null || !_visited.Add(pipeline.Id))
            return null;
        // The engine runs the saved rows and reads the graph only when there are none, so this does too.
        List<ActionDefinition> saved = [.. rows[pipeline.Id].Select(SavedSteps.OfRow)];
        return saved.Count switch
        {
            0 => Steps(SavedSteps.OfGraph(pipeline.GraphJsonCache), pipeline.Name),
            _ => Steps(saved, pipeline.Name),
        };
    }
}
