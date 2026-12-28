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

using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;

namespace NomNomzBot.Application.Economy.Services;

/// <summary>
/// Store catalog + redemptions (economy.md §3.4) — the spend surface. Items are CRUD; a purchase debits the
/// buyer through the ledger, records an immutable <c>CatalogPurchase</c>, fires the item's effect, and a refund
/// posts a reversing credit.
/// </summary>
public interface ICatalogService
{
    Task<Result<PagedList<CatalogItemDto>>> ListItemsAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    Task<Result<CatalogItemDto>> GetItemAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct = default
    );

    /// <summary>Creates an item (normalizes the name, rejects a duplicate with <c>ALREADY_EXISTS</c>, validates cost).</summary>
    Task<Result<CatalogItemDto>> CreateItemAsync(
        Guid broadcasterId,
        CreateCatalogItemRequest request,
        CancellationToken ct = default
    );

    /// <summary>Partial (PATCH) update — null fields are unchanged; a <c>Clear…</c> flag removes that limit.</summary>
    Task<Result<CatalogItemDto>> UpdateItemAsync(
        Guid broadcasterId,
        Guid itemId,
        UpdateCatalogItemRequest request,
        CancellationToken ct = default
    );

    /// <summary>Soft-deletes an item (existing purchases keep their name snapshot).</summary>
    Task<Result> DeleteItemAsync(Guid broadcasterId, Guid itemId, CancellationToken ct = default);

    /// <summary>
    /// The redemption flow: enforces enabled/permission/cooldown/stock, debits <c>Cost</c> via the ledger
    /// (INSUFFICIENT_FUNDS bubbles), records a completed <c>CatalogPurchase</c>, and publishes
    /// <c>CatalogItemPurchasedEvent</c> (which carries the <c>PipelineId</c> that triggers the item's effect).
    /// </summary>
    Task<Result<CatalogPurchaseDto>> PurchaseAsync(
        Guid broadcasterId,
        PurchaseRequest request,
        CancellationToken ct = default
    );

    /// <summary>
    /// The same purchase as <see cref="PurchaseAsync"/>, at most once per <paramref name="paymentId"/>: a second
    /// call buys nothing and returns ALREADY_RECORDED. The id replaces the key of the request.
    /// </summary>
    Task<Result<CatalogPurchaseDto>> PurchaseOnceAsync(
        Guid broadcasterId,
        PurchaseRequest request,
        Guid paymentId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Reverses a completed purchase once: a refunding credit, restored stock, the purchase marked Refunded and a
    /// refund row. A purchase that is already refunded fails with <c>ALREADY_REFUNDED</c> and moves nothing.
    /// </summary>
    Task<Result<CatalogPurchaseDto>> RefundPurchaseAsync(
        Guid broadcasterId,
        long purchaseId,
        RefundRequest request,
        CancellationToken ct = default
    );

    Task<Result<PagedList<CatalogPurchaseDto>>> ListPurchasesAsync(
        Guid broadcasterId,
        PurchaseFilter filter,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>
    /// The real, counted blast radius of deleting this catalog item (S-CONSEQ). <c>CatalogPurchase</c> carries
    /// <c>CatalogItemId</c>, so the purchase history that loses its item is an exhaustive FK count. Returns a
    /// failure when the item does not exist in this tenant — a missing item is never reported as a zero.
    /// </summary>
    Task<Result<BlastRadiusDto>> GetDeleteItemBlastRadiusAsync(
        Guid broadcasterId,
        Guid itemId,
        CancellationToken ct = default
    );
}
