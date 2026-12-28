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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Commands;

/// <summary>Every timer save passes here: see <see cref="BroadcastPipelineGuard"/>.</summary>
public sealed class BroadcastGuardedTimerManagementService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] ITimerManagementService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : ITimerManagementService
{
    public Task<Result<TimerDto>> CreateAsync(
        string broadcasterId,
        CreateTimerDto request,
        CancellationToken cancellationToken = default
    ) =>
        guard
            .CheckNewAsync(
                BroadcastPipelineGuard.ChannelOf(broadcasterId),
                request.Target,
                request.PipelineId,
                cancellationToken
            )
            .ThenAsync(() => inner.CreateAsync(broadcasterId, request, cancellationToken));

    public Task<Result<TimerDto>> UpdateAsync(
        string broadcasterId,
        Guid id,
        UpdateTimerDto request,
        CancellationToken cancellationToken = default
    ) =>
        CheckAsync(broadcasterId, id, request, cancellationToken)
            .ThenAsync(() => inner.UpdateAsync(broadcasterId, id, request, cancellationToken));

    // Turning on is the only side that needs the right; for a timer that is on, this changes nothing.
    public Task<Result<TimerDto>> ToggleAsync(
        string broadcasterId,
        Guid id,
        CancellationToken cancellationToken = default
    ) =>
        CheckAsync(broadcasterId, id, new() { IsEnabled = true }, cancellationToken)
            .ThenAsync(() => inner.ToggleAsync(broadcasterId, id, cancellationToken));

    public Task<Result<PagedList<TimerListItem>>> ListAsync(
        string broadcasterId,
        PaginationParams pagination,
        CancellationToken cancellationToken = default
    ) => inner.ListAsync(broadcasterId, pagination, cancellationToken);

    public Task<Result<TimerDto>> GetAsync(
        string broadcasterId,
        Guid id,
        CancellationToken cancellationToken = default
    ) => inner.GetAsync(broadcasterId, id, cancellationToken);

    public Task<Result> DeleteAsync(
        string broadcasterId,
        Guid id,
        CancellationToken cancellationToken = default
    ) => inner.DeleteAsync(broadcasterId, id, cancellationToken);

    private Task<Result> CheckAsync(
        string broadcasterId,
        Guid id,
        UpdateTimerDto request,
        CancellationToken ct
    )
    {
        Guid channel = BroadcastPipelineGuard.ChannelOf(broadcasterId);
        return guard.CheckUpdateAsync(
            channel,
            db.Timers.Where(row => row.BroadcasterId == channel && row.Id == id),
            new(request, request.Target, request.PipelineId, nameof(request.Name)),
            ct
        );
    }
}
