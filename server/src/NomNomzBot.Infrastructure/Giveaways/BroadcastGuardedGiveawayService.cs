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
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Giveaways;

/// <summary>
/// Every giveaway save passes here: see <see cref="BroadcastPipelineGuard"/>. Open and draw stay free: they
/// start what was set by somebody who may.
/// </summary>
public sealed class BroadcastGuardedGiveawayService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IGiveawayService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : IGiveawayService
{
    public Task<Result<GiveawayDto>> CreateAsync(
        Guid broadcasterId,
        UpsertGiveawayRequest request,
        CancellationToken ct = default
    ) =>
        guard
            .CheckNewAsync(broadcasterId, request.Target, request.PrizePipelineId, ct)
            .ThenAsync(() => inner.CreateAsync(broadcasterId, request, ct));

    public Task<Result<GiveawayDto>> UpdateAsync(
        Guid broadcasterId,
        Guid giveawayId,
        UpsertGiveawayRequest request,
        CancellationToken ct = default
    )
    {
        TriggerUpdate update = new(
            request,
            request.Target,
            request.PrizePipelineId,
            nameof(request.Title)
        )
        {
            ReplacesAll = true,
        };
        return guard
            .CheckUpdateAsync(
                broadcasterId,
                db.Giveaways.Where(row =>
                    row.BroadcasterId == broadcasterId && row.Id == giveawayId
                ),
                update,
                ct
            )
            .ThenAsync(() => inner.UpdateAsync(broadcasterId, giveawayId, request, ct));
    }

    public Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    ) => inner.DeleteAsync(broadcasterId, giveawayId, ct);

    public Task<Result<PagedList<GiveawayDto>>> ListAsync(
        Guid broadcasterId,
        GiveawayFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.ListAsync(broadcasterId, filter, pagination, ct);

    public Task<Result<GiveawayDto>> GetAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    ) => inner.GetAsync(broadcasterId, giveawayId, ct);

    public Task<Result<GiveawayDto>> OpenAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    ) => inner.OpenAsync(broadcasterId, giveawayId, ct);

    public Task<Result<GiveawayDto>> CloseAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    ) => inner.CloseAsync(broadcasterId, giveawayId, ct);

    public Task<Result<GiveawayEntryDto>> EnterAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid viewerUserId,
        CancellationToken ct = default
    ) => inner.EnterAsync(broadcasterId, giveawayId, viewerUserId, ct);

    public Task<Result<GiveawayEntryDto>> EnterAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid viewerUserId,
        EntrantAccount account,
        CancellationToken ct = default
    ) => inner.EnterAsync(broadcasterId, giveawayId, viewerUserId, account, ct);

    public Task<Result<PagedList<GiveawayEntryDto>>> GetEntriesAsync(
        Guid broadcasterId,
        Guid giveawayId,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.GetEntriesAsync(broadcasterId, giveawayId, pagination, ct);

    public Task<Result<IReadOnlyList<GiveawayWinnerDto>>> DrawAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    ) => inner.DrawAsync(broadcasterId, giveawayId, ct);

    public Task<Result<GiveawayWinnerDto>> RedrawAsync(
        Guid broadcasterId,
        Guid giveawayId,
        Guid winnerId,
        CancellationToken ct = default
    ) => inner.RedrawAsync(broadcasterId, giveawayId, winnerId, ct);

    public Task<Result<PagedList<GiveawayWinnerDto>>> GetWinnersAsync(
        Guid broadcasterId,
        Guid giveawayId,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.GetWinnersAsync(broadcasterId, giveawayId, pagination, ct);

    public Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid giveawayId,
        CancellationToken ct = default
    ) => inner.GetDeleteBlastRadiusAsync(broadcasterId, giveawayId, ct);
}
