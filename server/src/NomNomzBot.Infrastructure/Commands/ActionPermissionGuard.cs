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
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Domain.Commands.Enums;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Identity.Enums;

namespace NomNomzBot.Infrastructure.Commands;

/// <inheritdoc cref="IActionPermissionGuard"/>
public sealed class ActionPermissionGuard(
    IApplicationDbContext db,
    IActionAuthorizationService authorization
) : IActionPermissionGuard
{
    private const string RunPipeline = "run_pipeline";
    private const string SchedulePipeline = "schedule_pipeline";

    // One step as written in a graph: its type and the object that holds its parameters.
    private sealed record GraphAction(string Type, IReadOnlyDictionary<string, JsonElement> Values);

    public async Task<Result> CheckActionAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        string actionType,
        IReadOnlyDictionary<string, JsonElement>? parameters,
        CancellationToken cancellationToken = default
    )
    {
        GraphAction action = new(actionType, IgnoringCase(parameters));
        try
        {
            return await CheckAllAsync(broadcasterId, actingUserId, [action], cancellationToken);
        }
        catch (JsonException)
        {
            return Unreadable();
        }
    }

    public async Task<Result> CheckTargetAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        BindingTarget target,
        CancellationToken cancellationToken = default
    )
    {
        try
        {
            return await CheckAllAsync(
                broadcasterId,
                actingUserId,
                await TargetActionsAsync(broadcasterId, target, cancellationToken),
                cancellationToken
            );
        }
        catch (JsonException)
        {
            return Unreadable();
        }
    }

    private async Task<List<GraphAction>> TargetActionsAsync(
        Guid broadcasterId,
        BindingTarget target,
        CancellationToken cancellationToken
    )
    {
        if (target is { Kind: BindingTargetKind.Action, ActionType: { } actionType })
            return [new(actionType, IgnoringCase(target.Params))];

        if (!Guid.TryParse(target.Id, out Guid id))
            return [];

        if (target.Kind == BindingTargetKind.Pipeline)
            return await PipelineActionsAsync(broadcasterId, id, [], cancellationToken);

        Command? command = await db
            .Commands.AsNoTracking()
            .FirstOrDefaultAsync(
                c => c.Id == id && c.BroadcasterId == broadcasterId && c.DeletedAt == null,
                cancellationToken
            );
        return command is null
            ? []
            : await CommandActionsAsync(broadcasterId, command, [], cancellationToken);
    }

    public async Task<Result> CheckGraphAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        string? graphJson,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(graphJson))
            return Result.Success();

        try
        {
            return await CheckAllAsync(
                broadcasterId,
                actingUserId,
                Read(graphJson),
                cancellationToken
            );
        }
        catch (JsonException)
        {
            return Unreadable();
        }
    }

    // A graph that cannot be read cannot be checked, so it is refused.
    private static Result Unreadable() =>
        Result.Failure("The pipeline could not be read.", "VALIDATION_FAILED");

    private async Task<Result> CheckAllAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        IReadOnlyList<GraphAction> actions,
        CancellationToken cancellationToken
    )
    {
        Queue<GraphAction> pending = new(actions);
        HashSet<Guid> expanded = [];
        Dictionary<string, bool> decided = new(StringComparer.Ordinal);

        while (pending.TryDequeue(out GraphAction? action))
        {
            foreach (string key in KeysFor(action))
            {
                if (!decided.TryGetValue(key, out bool allowed))
                {
                    allowed = await MayAsync(broadcasterId, actingUserId, key, cancellationToken);
                    decided[key] = allowed;
                }

                if (!allowed)
                    return Result.Failure(
                        $"The action '{action.Type}' needs the permission '{key}'.",
                        "FORBIDDEN"
                    );
            }

            // Running or scheduling something else runs its actions, so they need the same permissions.
            foreach (
                GraphAction reached in await ReachedByAsync(
                    broadcasterId,
                    action,
                    expanded,
                    cancellationToken
                )
            )
                pending.Enqueue(reached);
        }

        return Result.Success();
    }

    private async Task<List<GraphAction>> ReachedByAsync(
        Guid broadcasterId,
        GraphAction action,
        HashSet<Guid> expanded,
        CancellationToken cancellationToken
    )
    {
        List<GraphAction> reached = [];
        if (string.Equals(action.Type, RunPipeline, StringComparison.OrdinalIgnoreCase))
        {
            if (TargetOf(action) is { } target)
                reached.AddRange(
                    await PipelineActionsAsync(broadcasterId, target, expanded, cancellationToken)
                );
            return reached;
        }

        if (!string.Equals(action.Type, SchedulePipeline, StringComparison.OrdinalIgnoreCase))
            return reached;

        if (TextOf(action, "action_type") is { } actionType)
            reached.Add(new(actionType, ObjectOf(action, "action_params")));

        if (TextOf(action, "pipeline") is { } pipelineName)
        {
            string wanted = pipelineName.Trim().ToLowerInvariant();
            List<Guid> named = await db
                .Pipelines.AsNoTracking()
                .Where(p => p.BroadcasterId == broadcasterId && p.Name.ToLower() == wanted)
                .Select(p => p.Id)
                .ToListAsync(cancellationToken);
            foreach (Guid id in named)
                reached.AddRange(
                    await PipelineActionsAsync(broadcasterId, id, expanded, cancellationToken)
                );
        }

        if (TextOf(action, "command") is { } commandName)
        {
            string wanted = commandName.Trim().TrimStart('!').ToLowerInvariant();
            Command? command = await db
                .Commands.AsNoTracking()
                .FirstOrDefaultAsync(
                    c =>
                        c.BroadcasterId == broadcasterId
                        && c.DeletedAt == null
                        && c.NameNormalized == wanted,
                    cancellationToken
                );
            if (command is not null)
                reached.AddRange(
                    await CommandActionsAsync(broadcasterId, command, expanded, cancellationToken)
                );
        }

        return reached;
    }

    // Follows a command the way CommandInvoker runs it: to another command, to one action, or to its pipeline.
    private async Task<List<GraphAction>> CommandActionsAsync(
        Guid broadcasterId,
        Command command,
        HashSet<Guid> expanded,
        CancellationToken cancellationToken
    )
    {
        for (Command? current = command; current is not null && expanded.Add(current.Id); )
        {
            BindingTarget? target = current.GetBindingTarget();
            if (target is { Kind: BindingTargetKind.Action, ActionType: { } actionType })
                return [new(actionType, IgnoringCase(target.Params))];

            if (target is not { Kind: BindingTargetKind.Command })
                return current.PipelineId is { } pipelineId
                    ? await PipelineActionsAsync(
                        broadcasterId,
                        pipelineId,
                        expanded,
                        cancellationToken
                    )
                    : [];

            if (!Guid.TryParse(target.Id, out Guid nextId))
                return [];

            current = await db
                .Commands.AsNoTracking()
                .FirstOrDefaultAsync(
                    c => c.Id == nextId && c.BroadcasterId == broadcasterId && c.DeletedAt == null,
                    cancellationToken
                );
        }

        return [];
    }

    private async Task<List<GraphAction>> PipelineActionsAsync(
        Guid broadcasterId,
        Guid pipelineId,
        HashSet<Guid> expanded,
        CancellationToken cancellationToken
    )
    {
        if (!expanded.Add(pipelineId))
            return [];

        string? graph = await db
            .Pipelines.AsNoTracking()
            .Where(p => p.Id == pipelineId && p.BroadcasterId == broadcasterId)
            .Select(p => p.GraphJsonCache)
            .FirstOrDefaultAsync(cancellationToken);
        List<GraphAction> actions = string.IsNullOrWhiteSpace(graph) ? [] : Read(graph);

        // The engine runs the step rows when there are any, and seeded or imported pipelines have only rows.
        var steps = await db
            .PipelineSteps.AsNoTracking()
            .Where(s => s.PipelineId == pipelineId && s.BroadcasterId == broadcasterId)
            .Select(s => new { s.ActionType, s.ConfigJson })
            .ToListAsync(cancellationToken);
        foreach (var step in steps)
        {
            List<GraphAction> configured = Read(step.ConfigJson);
            actions.AddRange(configured);
            actions.Add(new(step.ActionType, RootOf(step.ConfigJson)));
        }

        return actions;
    }

    private static Dictionary<string, JsonElement> RootOf(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        Dictionary<string, JsonElement> values = new(StringComparer.OrdinalIgnoreCase);
        if (document.RootElement.ValueKind == JsonValueKind.Object)
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
                values[property.Name] = property.Value.Clone();
        return values;
    }

    private static string? TextOf(GraphAction action, string parameter) =>
        action.Values.TryGetValue(parameter, out JsonElement value)
        && value.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()
            : null;

    private static Dictionary<string, JsonElement> ObjectOf(GraphAction action, string parameter) =>
        action.Values.TryGetValue(parameter, out JsonElement value)
        && value.ValueKind == JsonValueKind.Object
            ? value
                .EnumerateObject()
                .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Last().Value, StringComparer.OrdinalIgnoreCase)
            : [];

    private static Dictionary<string, JsonElement> IgnoringCase(
        IReadOnlyDictionary<string, JsonElement>? values
    )
    {
        Dictionary<string, JsonElement> copy = new(StringComparer.OrdinalIgnoreCase);
        foreach (
            KeyValuePair<string, JsonElement> value in values
                ?? new Dictionary<string, JsonElement>()
        )
            copy[value.Key] = value.Value;
        return copy;
    }

    private async Task<bool> MayAsync(
        Guid broadcasterId,
        Guid? actingUserId,
        string key,
        CancellationToken cancellationToken
    )
    {
        if (actingUserId is { } userId)
        {
            Result<bool> allowed = await authorization.AuthorizeActionAsync(
                userId,
                broadcasterId,
                key,
                cancellationToken
            );
            return allowed is { IsSuccess: true, Value: true };
        }

        Result<int> required = await authorization.GetEffectiveLevelAsync(
            broadcasterId,
            key,
            cancellationToken
        );
        return required.IsSuccess && required.Value <= ManagementRole.Moderator.ToLevel();
    }

    private static IEnumerable<string> KeysFor(GraphAction action)
    {
        if (ActionPermissionKeys.ByAction.TryGetValue(action.Type, out string? key))
            yield return key;

        foreach (
            (string type, string parameter, string parameterKey) in ActionPermissionKeys.ByParameter
        )
            if (
                string.Equals(type, action.Type, StringComparison.OrdinalIgnoreCase)
                && IsUsed(action.Values, parameter)
            )
                yield return parameterKey;
    }

    private static bool IsUsed(IReadOnlyDictionary<string, JsonElement> values, string parameter) =>
        values.TryGetValue(parameter, out JsonElement value)
        && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
        && !(
            value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString())
        );

    private static Guid? TargetOf(GraphAction action) =>
        Guid.TryParse(TextOf(action, "pipeline"), out Guid id) ? id : null;

    // Walks the whole document, so a step inside any block kind is found without knowing the block's shape.
    private static List<GraphAction> Read(string graphJson)
    {
        using JsonDocument document = JsonDocument.Parse(graphJson);
        List<GraphAction> found = [];
        Collect(document.RootElement, found);
        return found;
    }

    private static void Collect(JsonElement element, List<GraphAction> found)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
                Collect(item, found);
            return;
        }

        if (element.ValueKind != JsonValueKind.Object)
            return;

        Dictionary<string, JsonElement> values = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty property in element.EnumerateObject())
        {
            values[property.Name] = property.Value.Clone();
            Collect(property.Value, found);
        }

        if (
            values.TryGetValue("type", out JsonElement type)
            && type.ValueKind == JsonValueKind.String
        )
            found.Add(new GraphAction(type.GetString()!, values));
    }
}
