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
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Webhooks;
using NomNomzBot.Application.DTOs.Webhooks;
using NomNomzBot.Domain.Commands.ValueObjects;
using NomNomzBot.Domain.Webhooks.Entities;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Webhooks;

/// <summary>Every inbound webhook save passes here: see <see cref="BroadcastPipelineGuard"/>.</summary>
public sealed class BroadcastGuardedInboundWebhookEndpointService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] IInboundWebhookEndpointService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : IInboundWebhookEndpointService
{
    public Task<Result<InboundWebhookEndpointDto>> CreateAsync(
        Guid broadcasterId,
        Guid actorUserId,
        CreateInboundWebhookRequest request,
        CancellationToken ct = default
    ) =>
        guard
            .CheckNewAsync(broadcasterId, request.Target, request.TargetPipelineId, ct)
            .ThenAsync(() => inner.CreateAsync(broadcasterId, actorUserId, request, ct));

    public Task<Result<InboundWebhookEndpointDto>> UpdateAsync(
        Guid broadcasterId,
        Guid endpointId,
        UpdateInboundWebhookRequest request,
        CancellationToken ct = default
    ) =>
        guard
            .CheckUpdateAsync(
                broadcasterId,
                Stored(broadcasterId, endpointId),
                new(request, request.Target, request.TargetPipelineId, nameof(request.Name)),
                ct
            )
            .ThenAsync(() => inner.UpdateAsync(broadcasterId, endpointId, request, ct));

    // A new token is a new way to start what the webhook runs.
    public Task<Result<InboundWebhookEndpointDto>> RotateTokenAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    ) =>
        CheckStoredAsync(broadcasterId, endpointId, ct)
            .ThenAsync(() => inner.RotateTokenAsync(broadcasterId, endpointId, ct));

    public Task<Result<PagedList<InboundWebhookEndpointDto>>> ListAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.ListAsync(broadcasterId, pagination, ct);

    public Task<Result<InboundWebhookEndpointDto>> GetAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    ) => inner.GetAsync(broadcasterId, endpointId, ct);

    public Task<Result> DeleteAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    ) => inner.DeleteAsync(broadcasterId, endpointId, ct);

    public Task<Result<BlastRadiusDto>> GetDeleteBlastRadiusAsync(
        Guid broadcasterId,
        Guid endpointId,
        CancellationToken ct = default
    ) => inner.GetDeleteBlastRadiusAsync(broadcasterId, endpointId, ct);

    private IQueryable<InboundWebhookEndpoint> Stored(Guid channel, Guid id) =>
        db.InboundWebhookEndpoints.Where(row => row.BroadcasterId == channel && row.Id == id);

    private async Task<Result> CheckStoredAsync(Guid channel, Guid id, CancellationToken ct)
    {
        InboundWebhookEndpoint? endpoint = await Stored(channel, id)
            .AsNoTracking()
            .FirstOrDefaultAsync(ct);
        return await guard.CheckTargetsAsync(channel, [endpoint?.GetBindingTarget()], ct);
    }
}
