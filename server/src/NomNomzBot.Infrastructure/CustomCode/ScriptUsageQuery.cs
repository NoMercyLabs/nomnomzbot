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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Platform;
using NomNomzBot.Infrastructure.Commands;

namespace NomNomzBot.Infrastructure.CustomCode;

/// <summary>
/// Who runs a code script. A <c>run_code</c> step names its script in <c>ConfigJson</c>
/// (<c>code_script_id</c>, ULID or Guid); a command can also run a script directly. Every query is scoped
/// to one channel, and a deleted pipeline or row is not a user.
/// </summary>
internal static class ScriptUsageQuery
{
    private const string RunCodeAction = "run_code";
    private const string RunPipelineAction = "run_pipeline";

    private sealed record StepRow(Guid PipelineId, Guid? CodeScriptId, string? ConfigJson);

    /// <summary>One entry per step that runs the script, as the id of the step's pipeline.</summary>
    public static async Task<List<Guid>> StepPipelineIdsAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        Guid codeScriptId,
        CancellationToken ct
    )
    {
        List<StepRow> steps = await db
            .PipelineSteps.Where(step =>
                step.BroadcasterId == broadcasterId
                && (step.CodeScriptId == codeScriptId || step.ActionType == RunCodeAction)
                && db.Pipelines.Any(pipeline =>
                    pipeline.Id == step.PipelineId && pipeline.DeletedAt == null
                )
            )
            .Select(step => new StepRow(step.PipelineId, step.CodeScriptId, step.ConfigJson))
            .ToListAsync(ct);

        return
        [
            .. steps
                .Where(step =>
                    step.CodeScriptId == codeScriptId
                    || ReadScriptId(step.ConfigJson) == codeScriptId
                )
                .Select(step => step.PipelineId),
        ];
    }

    /// <summary>
    /// The pipelines plus their inline callers, transitively. An inline <c>run_pipeline</c> runs its target in
    /// the caller's context; a detached call starts on its own and adds nothing. A visited set ends a cycle.
    /// </summary>
    public static async Task<List<Guid>> WithInlineCallersAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        IReadOnlyList<Guid> pipelineIds,
        CancellationToken ct
    )
    {
        List<StepRow> calls = await db
            .PipelineSteps.Where(step =>
                step.BroadcasterId == broadcasterId
                && step.ActionType == RunPipelineAction
                && db.Pipelines.Any(pipeline =>
                    pipeline.Id == step.PipelineId && pipeline.DeletedAt == null
                )
            )
            .Select(step => new StepRow(step.PipelineId, step.CodeScriptId, step.ConfigJson))
            .ToListAsync(ct);

        ILookup<Guid, Guid> callersByTarget = calls
            .Select(call => (CallerId: call.PipelineId, Target: ReadInlineTarget(call.ConfigJson)))
            .Where(call => call.Target is not null)
            .ToLookup(call => call.Target!.Value, call => call.CallerId);

        HashSet<Guid> visited = [.. pipelineIds];
        Queue<Guid> pending = new(visited);
        while (pending.TryDequeue(out Guid target))
            foreach (Guid caller in callersByTarget[target])
                if (visited.Add(caller))
                    pending.Enqueue(caller);

        return [.. visited];
    }

    /// <summary>Every row of the channel that would run the script, each with the name the owner knows.</summary>
    public static async Task<List<BindingUsage>> FindUsagesAsync(
        IApplicationDbContext db,
        Guid broadcasterId,
        Guid codeScriptId,
        CancellationToken ct
    )
    {
        List<Guid> stepPipelines = await StepPipelineIdsAsync(db, broadcasterId, codeScriptId, ct);
        List<Guid> ids = await WithInlineCallersAsync(db, broadcasterId, stepPipelines, ct);

        List<BindingUsage> commands = await db
            .Commands.Where(c =>
                c.BroadcasterId == broadcasterId
                && c.DeletedAt == null
                && (
                    c.CodeScriptId == codeScriptId
                    || (
                        c.TargetKind == BindingTargetKind.Pipeline
                        && c.PipelineId != null
                        && ids.Contains(c.PipelineId.Value)
                    )
                )
            )
            .OrderBy(c => c.Name)
            .Select(c => Usage(BindingSurfaces.Command, c.Id, c.Name))
            .ToListAsync(ct);
        if (commands.Count == 0 && ids.Count == 0)
            return [];

        List<Guid> commandIds = commands.ConvertAll(usage => Guid.Parse(usage.Id));
        List<BindingUsage> usages = [.. commands];

        usages.AddRange(
            await db
                .Pipelines.Where(p =>
                    p.BroadcasterId == broadcasterId && p.DeletedAt == null && ids.Contains(p.Id)
                )
                .OrderBy(p => p.Name)
                .Select(p => Usage(BindingSurfaces.Pipeline, p.Id, p.Name))
                .ToListAsync(ct)
        );
        usages.AddRange(
            await db
                .Timers.Where(t =>
                    t.BroadcasterId == broadcasterId
                    && t.DeletedAt == null
                    && (
                        (
                            t.TargetKind == BindingTargetKind.Pipeline
                            && t.PipelineId != null
                            && ids.Contains(t.PipelineId.Value)
                        )
                        || (
                            t.TargetKind == BindingTargetKind.Command
                            && t.TargetCommandId != null
                            && commandIds.Contains(t.TargetCommandId.Value)
                        )
                    )
                )
                .OrderBy(t => t.Name)
                .Select(t => Usage(BindingSurfaces.Timer, t.Id, t.Name))
                .ToListAsync(ct)
        );
        usages.AddRange(
            await db
                .Rewards.Where(r =>
                    r.BroadcasterId == broadcasterId
                    && r.DeletedAt == null
                    && (
                        (
                            r.TargetKind == BindingTargetKind.Pipeline
                            && r.PipelineId != null
                            && ids.Contains(r.PipelineId.Value)
                        )
                        || (
                            r.TargetKind == BindingTargetKind.Command
                            && r.TargetCommandId != null
                            && commandIds.Contains(r.TargetCommandId.Value)
                        )
                    )
                )
                .OrderBy(r => r.Title)
                .Select(r => Usage(BindingSurfaces.Reward, r.Id, r.Title))
                .ToListAsync(ct)
        );
        usages.AddRange(
            await db
                .EventResponses.Where(e =>
                    e.BroadcasterId == broadcasterId
                    && (
                        (
                            e.TargetKind == BindingTargetKind.Pipeline
                            && e.PipelineId != null
                            && ids.Contains(e.PipelineId.Value)
                        )
                        || (
                            e.TargetKind == BindingTargetKind.Command
                            && e.TargetCommandId != null
                            && commandIds.Contains(e.TargetCommandId.Value)
                        )
                    )
                )
                .OrderBy(e => e.EventType)
                .Select(e => Usage(BindingSurfaces.EventResponse, e.Id, e.EventType))
                .ToListAsync(ct)
        );
        usages.AddRange(
            await db
                .ChatTriggers.Where(t =>
                    t.BroadcasterId == broadcasterId
                    && t.DeletedAt == null
                    && (
                        (
                            t.TargetKind == BindingTargetKind.Pipeline
                            && t.PipelineId != null
                            && ids.Contains(t.PipelineId.Value)
                        )
                        || (
                            t.TargetKind == BindingTargetKind.Command
                            && t.TargetCommandId != null
                            && commandIds.Contains(t.TargetCommandId.Value)
                        )
                    )
                )
                .OrderBy(t => t.Pattern)
                .Select(t => Usage(BindingSurfaces.ChatTrigger, t.Id, t.Pattern))
                .ToListAsync(ct)
        );
        usages.AddRange(
            await db
                .InboundWebhookEndpoints.Where(w =>
                    w.BroadcasterId == broadcasterId
                    && (
                        (
                            w.TargetKind == BindingTargetKind.Pipeline
                            && w.TargetPipelineId != null
                            && ids.Contains(w.TargetPipelineId.Value)
                        )
                        || (
                            w.TargetKind == BindingTargetKind.Command
                            && w.TargetCommandId != null
                            && commandIds.Contains(w.TargetCommandId.Value)
                        )
                    )
                )
                .OrderBy(w => w.Name)
                .Select(w => Usage(BindingSurfaces.Webhook, w.Id, w.Name))
                .ToListAsync(ct)
        );

        return usages;
    }

    private static BindingUsage Usage(string surface, Guid id, string name) =>
        new(surface, id.ToString(), name);

    private static Guid? ReadScriptId(string? configJson) =>
        OwnedIdCodec.TryDecode(ReadText(configJson, "code_script_id"), out Guid id) switch
        {
            true => id,
            false => null,
        };

    private static Guid? ReadInlineTarget(string? configJson)
    {
        string? mode = ReadText(configJson, "mode");
        if (string.Equals(mode, "detached", StringComparison.OrdinalIgnoreCase))
            return null;
        return Guid.TryParse(ReadText(configJson, "pipeline"), out Guid id) switch
        {
            true => id,
            false => null,
        };
    }

    private static string? ReadText(string? configJson, string property)
    {
        if (string.IsNullOrWhiteSpace(configJson))
            return null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(configJson);
            bool isText =
                document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(property, out JsonElement value)
                && value.ValueKind == JsonValueKind.String;
            return isText switch
            {
                true => document.RootElement.GetProperty(property).GetString(),
                false => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
