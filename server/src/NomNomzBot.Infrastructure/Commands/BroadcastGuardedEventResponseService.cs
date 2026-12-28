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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Domain.Commands.Entities;
using NomNomzBot.Infrastructure.Content.Commands;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>Every event response save passes here: see <see cref="BroadcastPipelineGuard"/>.</summary>
public sealed class BroadcastGuardedEventResponseService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IEventResponseService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : IEventResponseService
{
    public Task<Result<EventResponseDto>> UpsertAsync(
        string broadcasterId,
        string eventType,
        UpdateEventResponseDto request,
        CancellationToken cancellationToken = default
    )
    {
        Guid channel = BroadcastPipelineGuard.ChannelOf(broadcasterId);
        return guard
            .CheckUpdateAsync(
                channel,
                db.EventResponses.Where(row =>
                    row.BroadcasterId == channel && row.EventType == eventType
                ),
                new(request, request.Target, request.PipelineId),
                cancellationToken
            )
            .ThenAsync(() =>
                inner.UpsertAsync(broadcasterId, eventType, request, cancellationToken)
            );
    }

    public Task<Result<PagedList<EventResponseListItem>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    ) => inner.ListAsync(broadcasterId, pagination, cancellationToken);

    public Task<Result<EventResponseDto>> GetByEventTypeAsync(
        string broadcasterId,
        string eventType,
        CancellationToken cancellationToken = default
    ) => inner.GetByEventTypeAsync(broadcasterId, eventType, cancellationToken);

    public async Task<Result> ResetToDefaultAsync(
        string broadcasterId,
        string eventType,
        bool confirmed = false,
        CancellationToken cancellationToken = default
    )
    {
        Guid channel = BroadcastPipelineGuard.ChannelOf(broadcasterId);
        Result allowed = await CheckSuppliedFlowAsync(channel, eventType, cancellationToken);
        return allowed.IsSuccess switch
        {
            true => await inner.ResetToDefaultAsync(
                broadcasterId,
                eventType,
                confirmed,
                cancellationToken
            ),
            false => allowed,
        };
    }

    /// <summary>A reset switches the supplied flow on, so it needs the right when that flow ends the stream.</summary>
    private async Task<Result> CheckSuppliedFlowAsync(
        Guid channel,
        string eventType,
        CancellationToken ct
    )
    {
        if (SuppliedEventFlow.For(eventType) is not { } flow)
            return Result.Success();

        EventResponse? response = await db
            .EventResponses.AsNoTracking()
            .FirstOrDefaultAsync(
                row => row.BroadcasterId == channel && row.EventType == eventType,
                ct
            );
        if (response is null)
            return Result.Success();

        Result steps = await guard.CheckStepsAsync(
            channel,
            SavedSteps.OfGraph(flow.GraphJson()),
            flow.PipelineName,
            ct
        );
        if (steps.IsFailure)
            return steps;

        Pipeline? existing = await flow.FindPipelineAsync(db, response, ct);
        return await guard.CheckNewAsync(channel, target: null, existing?.Id, ct);
    }
}
