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
using NomNomzBot.Application.Commands.Builtin;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Platform;

namespace NomNomzBot.Infrastructure.Commands.Arguments;

/// <summary>
/// Reads what one command takes, by the same path a run follows: its reply, its script, or its pipeline with
/// every step, and on into each command and pipeline those start. It runs nothing. One reader, one command.
/// </summary>
internal sealed class CommandArgumentReader
{
    // Pipelines that start each other many ways over would otherwise be read again on every path.
    private const int MaximumSteps = 2000;

    private readonly CommandSources _sources;
    private readonly TemplateArgumentReader _templates;
    private readonly ActionConfigReader _configs;
    private readonly ArgumentReads _typed = new();
    private readonly HashSet<Guid> _open = [];
    private int _steps;

    public CommandArgumentReader(
        CommandSources sources,
        IReadOnlyDictionary<string, IReadOnlyList<PipelineActionFieldDescriptor>> actionFields
    )
    {
        _sources = sources;
        _templates = new(sources.PickLists);
        _configs = new(actionFields, _templates);
    }

    public IReadOnlyList<CommandArgument> Read(Command command)
    {
        ReadCommand(command, _typed);
        return _typed.ToArguments();
    }

    private void ReadCommand(Command command, IArgumentReads reads)
    {
        if (!_open.Add(command.Id))
            return;

        switch (command.TargetKind)
        {
            case BindingTargetKind.Command when command.TargetCommandId is { } targetId:
                ReadCommandById(targetId, reads);
                break;
            case BindingTargetKind.Action when command.TargetActionType is { Length: > 0 } action:
                ReadAction(action, StepValues.Parse(command.TargetActionParamsJson), reads);
                break;
            default:
                ReadTier(command, reads);
                break;
        }

        _open.Remove(command.Id);
    }

    private void ReadTier(Command command, IArgumentReads reads)
    {
        switch (command.Tier)
        {
            case "template":
                ReadReplies(command, reads);
                break;
            case "code" when command.CodeScriptId is { } scriptId:
                ReadScript(scriptId);
                break;
            case "pipeline" or "code" when command.PipelineId is { } pipelineId:
                ReadPipelineById(pipelineId, reads);
                break;
        }
    }

    private void ReadReplies(Command command, IArgumentReads reads)
    {
        if (command.TemplateResponses is not { Count: > 0 } replies)
        {
            _templates.Read(command.TemplateResponse, ArgumentUse.Reply, reads);
            return;
        }

        foreach (string reply in replies)
            _templates.Read(reply, ArgumentUse.Reply, reads);
    }

    private void ReadCommandById(Guid id, IArgumentReads reads)
    {
        if (_sources.Commands.TryGetValue(id, out Command? command))
            ReadCommand(command, reads);
    }

    // A script always gets the words as they were typed, also inside a called pipeline.
    private void ReadScript(Guid id)
    {
        if (_sources.Scripts.TryGetValue(id, out ArgumentReads? script))
            _typed.Add(script);
    }

    private void ReadPipelineById(Guid id, IArgumentReads reads)
    {
        if (_sources.Pipelines.TryGetValue(id, out Pipeline? pipeline))
            ReadPipeline(pipeline, reads);
    }

    private void ReadPipeline(Pipeline pipeline, IArgumentReads reads)
    {
        if (!_open.Add(pipeline.Id))
            return;

        foreach (PipelineStep step in _sources.Steps[pipeline.Id])
        {
            if (++_steps > MaximumSteps)
                break;

            ReadStep(step, reads);
        }

        _open.Remove(pipeline.Id);
    }

    private void ReadStep(PipelineStep step, IArgumentReads reads)
    {
        foreach (PipelineStepCondition condition in step.Conditions)
        {
            ReadOperand(condition.LeftOperand, reads);
            _templates.Read(condition.RightOperand, ArgumentUse.Text, reads);
            ReadBlock(StepValues.Parse(condition.ParametersJson), reads);
        }

        ReadBlock(StepValues.Parse(step.BlockConfigJson), reads);
        if (step.CodeScriptId is { } scriptId)
            ReadScript(scriptId);

        ReadAction(step.ActionType, StepValues.Parse(step.ConfigJson), reads);
    }

    private void ReadBlock(StepValues block, IArgumentReads reads)
    {
        ReadOperand(block.Text("list_var"), reads);
        foreach (JsonElement value in block.All.Values)
            _configs.ReadValue(value, ArgumentUse.Text, reads);
    }

    // The left side of a check and the list of a loop may name a variable without the braces.
    private void ReadOperand(string? operand, IArgumentReads reads)
    {
        if (string.IsNullOrWhiteSpace(operand))
            return;

        if (operand.Contains('{'))
            _templates.Read(operand, ArgumentUse.Text, reads);
        else
            _templates.ReadVariable(operand, ArgumentUse.Text, reads);
    }

    private void ReadAction(string actionType, StepValues values, IArgumentReads reads)
    {
        switch (actionType)
        {
            case "run_pipeline":
                ReadCalledPipeline(values, reads);
                break;
            case "schedule_pipeline":
                ReadScheduled(values, reads);
                break;
            case "run_code" when OwnedIdCodec.TryDecode(values.Text("code_script_id"), out Guid id):
                ReadScript(id);
                break;
            default:
                _configs.Read(actionType, values.All, reads);
                break;
        }
    }

    private void ReadCalledPipeline(StepValues values, IArgumentReads reads)
    {
        if (!OwnedIdCodec.TryDecode(values.Text("pipeline"), out Guid id))
            return;

        Dictionary<string, string> named = values
            .Object("named_args")
            .All.ToDictionary(
                pair => pair.Key,
                pair => pair.Value.ToString(),
                StringComparer.OrdinalIgnoreCase
            );
        CalledPipelineReads called = new(
            reads,
            _templates,
            values.List("args"),
            named,
            sharesCaller: !IsNamed(values.Text("mode"), "detached")
        );
        ReadPipelineById(id, called);
    }

    private void ReadScheduled(StepValues values, IArgumentReads reads)
    {
        if (values.Text("command") is { Length: > 0 } commandName)
        {
            string wanted = commandName.TrimStart('!');
            Command? command = _sources.Commands.Values.FirstOrDefault(candidate =>
                IsNamed(candidate.Name.TrimStart('!'), wanted)
            );
            if (command is not null)
                ReadCommand(command, reads);
        }
        else if (values.Text("action_type") is { Length: > 0 } actionType)
        {
            ReadAction(actionType, values.Object("action_params"), reads);
        }
        else if (values.Text("pipeline") is { Length: > 0 } pipelineName)
        {
            Pipeline? pipeline = _sources.Pipelines.Values.FirstOrDefault(candidate =>
                IsNamed(candidate.Name, pipelineName)
            );
            if (pipeline is not null)
                ReadPipeline(pipeline, reads);
        }
    }

    private static bool IsNamed(string? name, string wanted) =>
        string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase);
}
