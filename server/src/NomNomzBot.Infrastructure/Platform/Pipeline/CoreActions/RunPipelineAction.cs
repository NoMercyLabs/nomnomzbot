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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Localization;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Commands;
using NomNomzBot.Infrastructure.Platform.Eventing;

namespace NomNomzBot.Infrastructure.Platform.Pipeline.CoreActions;

/// <summary>
/// Invokes another of the channel's pipelines (pipeline-control-flow.md D4). Two modes:
///
/// - <c>inline</c> (default) — runs within the CALLER's own execution: shares its Run-scope
///   variables and its recursion-depth counter (<see cref="PipelineExecutionContext.CallDepth"/>),
///   and — if the callee reaches a <c>return_value</c> step — binds the result into
///   <c>{{call.result}}</c> for the caller's next step. A failing/aborted callee makes THIS step
///   fail, exactly like any other action — an enclosing <c>try</c> at the call site catches it the
///   same way it catches every other failing leaf.
/// - <c>detached</c> — dispatches an entirely independent run via <see cref="IPipelineEngine.ExecuteAsync"/>
///   (fresh context, own <c>PipelineExecution</c> row, own concurrency gate); never shares variables
///   back and never populates <c>{{call.result}}</c> (pipeline-tree-and-editor.md §2.2). <c>wait</c>
///   (default <c>true</c>) blocks for the detached run's outcome; <c>false</c> fires it and returns
///   immediately without waiting.
///
/// Both modes fail closed when the target pipeline id does not resolve to a pipeline owned by the
/// CALLER's own channel or by the main channel a linked one runs. The callee then runs in the caller's
/// chat. A pipeline can never reach into another streamer's automation (platform-conventions.md tenant isolation).
/// </summary>
public sealed class RunPipelineAction : ICommandAction
{
    // Resolved lazily per call, never captured — PipelineEngine itself is constructed from
    // IEnumerable<ICommandAction> (this action included), so taking IPipelineEngine directly in the
    // constructor would be a circular DI dependency. IServiceProvider has no such cycle; the same
    // scope this action was resolved in hands back the very same scoped IPipelineEngine instance.
    private readonly IServiceProvider _serviceProvider;
    private readonly IApplicationDbContext _db;
    private readonly DetachedWork _detached;

    public RunPipelineAction(
        IServiceProvider serviceProvider,
        IApplicationDbContext db,
        DetachedWork detached
    )
    {
        _serviceProvider = serviceProvider;
        _db = db;
        _detached = detached;
    }

    public string ActionType => "run_pipeline";

    public LocalizedText Category => new("pipeline.category.flow");

    public LocalizedText Description => new("pipeline.run_pipeline.description");

    public IReadOnlyList<PipelineActionFieldDescriptor> Fields =>
        [
            new(
                "pipeline",
                PipelineActionFieldKind.Pipeline,
                Required: true,
                Description: new("pipeline.run_pipeline.pipeline.help")
            ),
            new(
                "mode",
                PipelineActionFieldKind.Enum,
                Required: false,
                Options: ["inline", "detached"],
                Description: new("pipeline.run_pipeline.mode.help")
            ),
            new(
                "args",
                PipelineActionFieldKind.Text,
                Required: false,
                Repeatable: true,
                Templated: true,
                Description: new("pipeline.run_pipeline.args.help")
            ),
            new(
                "named_args",
                PipelineActionFieldKind.KeyValueMap,
                Required: false,
                Templated: true,
                Description: new("pipeline.run_pipeline.named_args.help")
            ),
            new(
                "wait",
                PipelineActionFieldKind.Boolean,
                Required: false,
                Description: new("pipeline.run_pipeline.wait.help")
            ),
        ];

    public async Task<ActionResult> ExecuteAsync(
        PipelineExecutionContext ctx,
        ActionDefinition action
    )
    {
        string? pipelineIdRaw = action.GetString("pipeline");
        if (!Guid.TryParse(pipelineIdRaw, out Guid targetPipelineId))
            return ActionResult.Failure("run_pipeline requires a valid 'pipeline' id");

        string mode = action.GetString("mode") ?? "inline";
        List<string>? args = GetArgsList(action);
        Dictionary<string, string>? namedArgs = GetNamedArgsMap(action);
        IPipelineEngine engine = _serviceProvider.GetRequiredService<IPipelineEngine>();

        if (string.Equals(mode, "detached", StringComparison.OrdinalIgnoreCase))
            return await ExecuteDetachedAsync(
                engine,
                ctx,
                targetPipelineId,
                args,
                namedArgs,
                action
            );

        Result<string?> inlineResult = await engine.RunInlineSubPipelineAsync(
            ctx,
            targetPipelineId,
            args,
            namedArgs,
            ctx.CancellationToken
        );

        if (inlineResult.IsFailure)
            return ActionResult.Failure(
                inlineResult.ErrorMessage ?? "run_pipeline inline call failed"
            );

        ctx.Variables[PipelineEngineVariables.CallResult] = inlineResult.Value ?? string.Empty;
        return ActionResult.Success(inlineResult.Value);
    }

    private async Task<ActionResult> ExecuteDetachedAsync(
        IPipelineEngine engine,
        PipelineExecutionContext ctx,
        Guid targetPipelineId,
        List<string>? args,
        Dictionary<string, string>? namedArgs,
        ActionDefinition action
    )
    {
        // Fail closed up front — never spawn a detached run against a pipeline this channel does
        // not run, whether or not the caller waits for it.
        List<Guid> channels = await ConfigOwner.OwnAndConfigAsync(
            _db,
            ctx.BroadcasterId,
            ctx.CancellationToken
        );
        NomNomzBot.Domain.Commands.Entities.Pipeline? target = await _db.PipelinesOf(channels)
            .AsNoTracking()
            .FirstOrDefaultAsync(
                pipeline => pipeline.Id == targetPipelineId,
                ctx.CancellationToken
            );
        if (target is null)
            return ActionResult.Failure("run_pipeline: target pipeline not found in this channel");
        if (!target.IsEnabled)
            return ActionResult.Success("The pipeline is switched off, so nothing ran.");

        IReadOnlyList<PipelineInputDefinition> definitions = PipelineInputs.Parse(
            target.ParameterNamesJson
        );
        if (definitions.Count > 0 && namedArgs is not null)
        {
            string? unknownName = namedArgs.Keys.FirstOrDefault(name =>
                definitions.All(definition => definition.Name != name)
            );
            if (unknownName is not null)
                return ActionResult.Failure(
                    $"run_pipeline: '{unknownName}' is not a declared parameter of the target pipeline"
                );
        }
        Result<Dictionary<string, string>> binding = PipelineInputs.BindStrings(
            definitions,
            definitions.Count == 0 ? null : namedArgs
        );
        if (binding.IsFailure)
            return ActionResult.Failure(binding.ErrorMessage!);

        Dictionary<string, string> initialVariables = [];
        if (args is not null)
            for (int i = 0; i < args.Count; i++)
                initialVariables[$"args.{i + 1}"] = args[i];
        // Detached mode has no shared PipelineExecutionContext to bind into (fresh context — the
        // whole point of "detached"), so a named arg is seeded straight into the new run's
        // InitialVariables, same mechanism a webhook/timer trigger already uses to seed its own.
        if (namedArgs is not null)
            foreach ((string name, string value) in namedArgs)
                initialVariables[name] = value;
        foreach ((string name, string value) in binding.Value)
            initialVariables[name] = value;
        // The standing of the caller's run, never the owner's: a script or widget runs this step as the owner.
        initialVariables["user.role"] = ctx.Variables.GetValueOrDefault("user.role", "viewer");

        PipelineRequest request = new()
        {
            BroadcasterId = ctx.BroadcasterId,
            PipelineId = targetPipelineId,
            TriggeredByUserId = ctx.TriggeredByUserId,
            TriggeredByPlatform =
                ctx.TriggeredByPlatform ?? ctx.Variables.GetValueOrDefault("user.provider"),
            TriggeredByDisplayName = ctx.TriggeredByDisplayName,
            MessageId = ctx.MessageId,
            RawMessage = ctx.RawMessage,
            ReplyKind = ctx.ReplyKind,
            IsReplay = ctx.IsReplay,
            InitialVariables = initialVariables,
        };

        bool wait = action.GetBool("wait", defaultValue: true);
        if (!wait)
        {
            _ = _detached.RunNow(stopping => engine.ExecuteAsync(request, stopping));
            return ActionResult.Success("detached run dispatched");
        }

        PipelineExecutionResult detachedResult = await engine.ExecuteAsync(
            request,
            ctx.CancellationToken
        );
        bool succeeded =
            detachedResult.Outcome is PipelineOutcome.Completed or PipelineOutcome.Stopped;
        // The child's step logs stay in the child, so the parent's step carries the mark for the replay.
        bool leftStepsOut = detachedResult.StepLogs.Any(step =>
            step.Output == ReplaySteps.SkippedOutput
        );
        return succeeded switch
        {
            true => ActionResult.Success(
                leftStepsOut ? ReplaySteps.SkippedOutput : $"detached run {detachedResult.Outcome}"
            ),
            false => ActionResult.Failure(
                detachedResult.ErrorMessage ?? $"detached run {detachedResult.Outcome}"
            ),
        };
    }

    /// <summary>Legacy positional args — a callee reads these as <c>{{args.1}}</c>..<c>{{args.N}}</c>,
    /// same as a chat-command invocation today. Coexists with <see cref="GetNamedArgsMap"/>'s
    /// named binding (S-PIPE-TREE-d2b(a)); a caller may use either or both.</summary>
    private static List<string>? GetArgsList(ActionDefinition action)
    {
        if (
            action.Parameters is null
            || !action.Parameters.TryGetValue("args", out JsonElement elem)
        )
            return null;

        if (elem.ValueKind != JsonValueKind.Array)
            return null;

        List<string> result = [];
        foreach (JsonElement item in elem.EnumerateArray())
            result.Add(
                item.ValueKind == JsonValueKind.String ? item.GetString() ?? "" : item.ToString()
            );
        return result;
    }

    /// <summary>Named argument bindings (S-PIPE-TREE-d2b(a)) — an object map of parameter name →
    /// (already template-resolved, by the engine's central pass) value. Binds by NAME at the callee,
    /// independent of the order the caller declared them in this map.</summary>
    private static Dictionary<string, string>? GetNamedArgsMap(ActionDefinition action)
    {
        if (
            action.Parameters is null
            || !action.Parameters.TryGetValue("named_args", out JsonElement elem)
        )
            return null;

        if (elem.ValueKind != JsonValueKind.Object)
            return null;

        Dictionary<string, string> result = [];
        foreach (JsonProperty property in elem.EnumerateObject())
            result[property.Name] = (property.Value.ValueKind == JsonValueKind.String) switch
            {
                true => property.Value.GetString() ?? "",
                false => property.Value.ToString(),
            };
        return result;
    }
}
