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
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Obs;
using NomNomzBot.Infrastructure.Obs.PipelineActions;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Every pipeline save passes here. A saved pipeline later runs from chat, a timer or an event with no person
/// behind it, so the person who adds or changes a step that can start or stop the stream needs the broadcast
/// right at the save. A step that was already saved stays as it is, so others can still edit around it.
/// </summary>
public sealed class BroadcastGuardedPipelineService(
    IPipelineService inner,
    ObsBroadcastRight broadcast
) : IPipelineService
{
    private const string Refusal =
        "Adding or changing a step that can start, stop or pause the stream or a recording needs the broadcast control permission (obs:control:broadcast).";

    public async Task<Result<PipelineDto>> CreateAsync(
        string broadcasterId,
        CreatePipelineDto request,
        CancellationToken ct = default
    )
    {
        if (
            BroadcastStepsOf(request.GraphJsonCache).Count > 0
            && !await MayBroadcastAsync(broadcasterId, ct)
        )
            return Result.Failure<PipelineDto>(Refusal, "FORBIDDEN");
        return await inner.CreateAsync(broadcasterId, request, ct);
    }

    public async Task<Result<PipelineDto>> UpdateAsync(
        string broadcasterId,
        Guid id,
        UpdatePipelineDto request,
        CancellationToken ct = default
    )
    {
        List<ActionDefinition> wanted = BroadcastStepsOf(request.GraphJsonCache);
        if (wanted.Count > 0)
        {
            Result<PipelineDto> stored = await inner.GetAsync(broadcasterId, id, ct);
            if (stored.IsFailure)
                return stored;
            if (
                AddsAStep(wanted, BroadcastStepsOf(stored.Value.GraphJsonCache))
                && !await MayBroadcastAsync(broadcasterId, ct)
            )
                return Result.Failure<PipelineDto>(Refusal, "FORBIDDEN");
        }
        return await inner.UpdateAsync(broadcasterId, id, request, ct);
    }

    public Task<Result<PagedList<PipelineListItemDto>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.ListAsync(broadcasterId, pagination, ct);

    public Task<Result<PipelineDto>> GetAsync(
        string broadcasterId,
        Guid id,
        CancellationToken ct = default
    ) => inner.GetAsync(broadcasterId, id, ct);

    public Task<Result> DeleteAsync(
        string broadcasterId,
        Guid id,
        CancellationToken ct = default
    ) => inner.DeleteAsync(broadcasterId, id, ct);

    public Task<Result<string?>> ValidateGraphAsync(
        object? graph,
        CancellationToken ct = default
    ) => inner.ValidateGraphAsync(graph, ct);

    public Task<Result<PipelineBlastRadiusDto>> GetBlastRadiusAsync(
        string broadcasterId,
        Guid id,
        CancellationToken ct = default
    ) => inner.GetBlastRadiusAsync(broadcasterId, id, ct);

    // An id that is not a channel gets its own refusal from the service itself.
    private async Task<bool> MayBroadcastAsync(string broadcasterId, CancellationToken ct) =>
        !Guid.TryParse(broadcasterId, out Guid channel) || await broadcast.IsHeldAsync(channel, ct);

    private static List<ActionDefinition> BroadcastStepsOf(object? graph)
    {
        if (graph is null)
            return [];
        try
        {
            PipelineDefinition? definition = JsonSerializer
                .SerializeToElement(graph)
                .Deserialize<PipelineDefinition>();
            return
            [
                .. (definition?.Steps ?? [])
                    .Select(step => step.Action)
                    .Where(ObsBroadcastSteps.NeedsRight),
            ];
        }
        catch (JsonException)
        {
            return []; // the save itself refuses a graph it cannot read
        }
    }

    private static bool AddsAStep(List<ActionDefinition> wanted, List<ActionDefinition> stored)
    {
        foreach (ActionDefinition step in wanted)
        {
            int match = stored.FindIndex(known => IsSameStep(known, step));
            if (match < 0)
                return true;
            stored.RemoveAt(match); // one saved step covers one step, not a copy of it
        }
        return false;
    }

    private static bool IsSameStep(ActionDefinition left, ActionDefinition right)
    {
        Dictionary<string, JsonElement> before = left.Parameters ?? [];
        Dictionary<string, JsonElement> after = right.Parameters ?? [];
        return left.Type == right.Type
            && before.Count == after.Count
            && before.All(field =>
                after.TryGetValue(field.Key, out JsonElement value)
                && JsonElement.DeepEquals(field.Value, value)
            );
    }
}
