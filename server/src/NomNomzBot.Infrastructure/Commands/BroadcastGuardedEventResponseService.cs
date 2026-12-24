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

using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>Every event response save passes here: see <see cref="BroadcastPipelineGuard"/>.</summary>
public sealed class BroadcastGuardedEventResponseService(
    IEventResponseService inner,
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

    public Task<Result> ResetToDefaultAsync(
        string broadcasterId,
        string eventType,
        bool confirmed = false,
        CancellationToken cancellationToken = default
    ) => inner.ResetToDefaultAsync(broadcasterId, eventType, confirmed, cancellationToken);
}
