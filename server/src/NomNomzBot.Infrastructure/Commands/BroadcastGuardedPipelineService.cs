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

using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>
/// Every pipeline save passes here: see <see cref="BroadcastPipelineGuard"/>. A saved pipeline later runs with
/// no person behind it, so without the broadcast right a person can only disable, describe, rename or delete a
/// pipeline that reaches the stream or a recording.
/// </summary>
public sealed class BroadcastGuardedPipelineService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IPipelineService inner,
    BroadcastPipelineGuard guard
) : IPipelineService
{
    public Task<Result<PipelineDto>> CreateAsync(
        string broadcasterId,
        CreatePipelineDto request,
        CancellationToken ct = default
    ) =>
        guard
            .CheckStepsAsync(
                BroadcastPipelineGuard.ChannelOf(broadcasterId),
                SavedSteps.OfGraph(request.GraphJsonCache),
                request.Name,
                ct
            )
            .ThenAsync(() => inner.CreateAsync(broadcasterId, request, ct));

    public async Task<Result<PipelineDto>> UpdateAsync(
        string broadcasterId,
        Guid id,
        UpdatePipelineDto request,
        CancellationToken ct = default
    )
    {
        Guid channel = BroadcastPipelineGuard.ChannelOf(broadcasterId);
        if (!await guard.MayDecideAsync(channel, ct))
        {
            Result<PipelineDto> stored = await inner.GetAsync(broadcasterId, id, ct);
            if (stored.IsFailure)
                return stored;
            Result allowed = await CheckUpdateAsync(channel, stored.Value, request, ct);
            if (allowed.IsFailure)
                return allowed.ToTyped<PipelineDto>();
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

    private async Task<Result> CheckUpdateAsync(
        Guid channel,
        PipelineDto stored,
        UpdatePipelineDto request,
        CancellationToken ct
    )
    {
        PipelineIdentity pipeline = new(stored.Id, stored.Name);
        if (ChangesWhatRuns(stored, request))
            return await guard.CheckPipelineAsync(
                channel,
                pipeline,
                SavedSteps.OfGraph(request.GraphJsonCache),
                ct
            );
        if (
            request.Name is { } name
            && !string.Equals(name.Trim(), stored.Name, StringComparison.OrdinalIgnoreCase)
        )
            return await guard.CheckRenameAsync(channel, stored.Id, name, ct);
        return Result.Success();
    }

    private static bool ChangesWhatRuns(PipelineDto stored, UpdatePipelineDto request) =>
        (request.IsEnabled == true && !stored.IsEnabled)
        || Differs(request.GraphJsonCache, stored.GraphJsonCache)
        || Differs(request.TriggerKind, stored.TriggerKind)
        || Differs(request.Inputs, stored.Inputs);

    // A field that is not sent stays as it is.
    private static bool Differs(object? wanted, object? stored) =>
        wanted is not null && !SavedValue.IsSame(SavedValue.Of(wanted), SavedValue.Of(stored));
}
