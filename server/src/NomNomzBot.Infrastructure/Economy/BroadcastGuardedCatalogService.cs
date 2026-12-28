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
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;
using NomNomzBot.Infrastructure.Obs;

namespace NomNomzBot.Infrastructure.Economy;

/// <summary>Every store item save passes here: see <see cref="BroadcastPipelineGuard"/>.</summary>
public sealed class BroadcastGuardedCatalogService(
    [FromKeyedServices(BroadcastPipelineGuard.Unguarded)] ICatalogService inner,
    BroadcastPipelineGuard guard,
    IApplicationDbContext db
) : ICatalogService
{
    public Task<Result<CatalogItemDto>> CreateItemAsync(
        Guid broadcasterId,
        CreateCatalogItemRequest request,
        CancellationToken ct = default
    ) =>
        guard
            .CheckNewAsync(broadcasterId, request.Target, request.PipelineId, ct)
            .ThenAsync(() => inner.CreateItemAsync(broadcasterId, request, ct));

    public Task<Result<CatalogItemDto>> UpdateItemAsync(
        Guid broadcasterId,
        Guid itemId,
        UpdateCatalogItemRequest request,
        CancellationToken ct = default
    )
    {
        TriggerUpdate update = new(
            request,
            request.Target,
            request.PipelineId,
            nameof(request.Name),
            nameof(request.Description),
            nameof(request.IconUrl),
            nameof(request.SortOrder)
        );
        return guard
            .CheckUpdateAsync(
                broadcasterId,
                db.CatalogItems.Where(row =>
                    row.BroadcasterId == broadcasterId && row.Id == itemId
                ),
                update,
                ct
            )
            .ThenAsync(() => inner.UpdateItemAsync(broadcasterId, itemId, request, ct));
    }

    public Task<Result<PagedList<CatalogItemDto>>> ListItemsAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.ListItemsAsync(broadcasterId, pagination, ct);

    public Task<Result<CatalogItemDto>> GetItemAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct = default
    ) => inner.GetItemAsync(broadcasterId, itemId, ct);

    public Task<Result> DeleteItemAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct = default
    ) => inner.DeleteItemAsync(broadcasterId, itemId, ct);

    public Task<Result<CatalogPurchaseDto>> PurchaseAsync(
        Guid broadcasterId,
        PurchaseRequest request,
        CancellationToken ct = default
    ) => inner.PurchaseAsync(broadcasterId, request, ct);

    public Task<Result<CatalogPurchaseDto>> PurchaseOnceAsync(
        Guid broadcasterId,
        PurchaseRequest request,
        Guid paymentId,
        CancellationToken ct = default
    ) => inner.PurchaseOnceAsync(broadcasterId, request, paymentId, ct);

    public Task<Result<CatalogPurchaseDto>> RefundPurchaseAsync(
        Guid broadcasterId,
        long purchaseId,
        RefundRequest request,
        CancellationToken ct = default
    ) => inner.RefundPurchaseAsync(broadcasterId, purchaseId, request, ct);

    public Task<Result<PagedList<CatalogPurchaseDto>>> ListPurchasesAsync(
        Guid broadcasterId,
        PurchaseFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    ) => inner.ListPurchasesAsync(broadcasterId, filter, pagination, ct);

    public Task<Result<BlastRadiusDto>> GetDeleteItemBlastRadiusAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct = default
    ) => inner.GetDeleteItemBlastRadiusAsync(broadcasterId, itemId, ct);
}
