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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The store catalog + redemptions (economy.md §5). Item CRUD is management-floored; a purchase is community
/// (the item's own <c>Permission</c> is enforced in the service against the caller's resolved level — which the
/// controller resolves server-side, never trusting the body for the buyer identity or level).
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/economy/catalog")]
[Authorize]
[Tags("Economy — Catalog")]
[StreamerSettings]
public class CatalogController(
    ICatalogService catalog,
    IRoleResolver roles,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>List the channel's catalog items, paginated.</summary>
    [HttpGet]
    [RequireAction("economy:catalog:read")]
    [ProducesResponseType<PaginatedResponse<CatalogItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListItems(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<CatalogItemDto>> result = await catalog.ListItemsAsync(
            broadcasterId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Read a single catalog item by id.</summary>
    [HttpGet("{itemId:guid}")]
    [RequireAction("economy:catalog:read")]
    [ProducesResponseType<StatusResponseDto<CatalogItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetItem(string channelId, Guid itemId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await catalog.GetItemAsync(broadcasterId, itemId, ct));
    }

    /// <summary>Create a new catalog item for the channel.</summary>
    [HttpPost]
    [RequireAction("economy:catalog:create")]
    public async Task<IActionResult> CreateItem(
        string channelId,
        [FromBody] CreateCatalogItemRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await catalog.CreateItemAsync(broadcasterId, request, ct));
    }

    /// <summary>Partially update an existing catalog item.</summary>
    [HttpPatch("{itemId:guid}")]
    [RequireAction("economy:catalog:update")]
    public async Task<IActionResult> UpdateItem(
        string channelId,
        Guid itemId,
        [FromBody] UpdateCatalogItemRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await catalog.UpdateItemAsync(broadcasterId, itemId, request, ct));
    }

    /// <summary>
    /// Real, counted blast radius for deleting this catalog item (S-CONSEQ). The dashboard MUST call this and render the
    /// result before the confirm can proceed.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("{itemId:guid}/blast-radius")]
    [RequireAction("economy:catalog:read")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeleteItemBlastRadius(
        string channelId,
        Guid itemId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(
            await catalog.GetDeleteItemBlastRadiusAsync(broadcasterId, itemId, ct)
        );
    }

    /// <summary>Delete a catalog item from the channel's store. The confirm step calls
    /// <see cref="GetDeleteItemBlastRadius"/> first and shows the counted dependents before this runs.</summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{itemId:guid}")]
    [RequireAction("economy:catalog:delete")]
    public async Task<IActionResult> DeleteItem(string channelId, Guid itemId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await catalog.DeleteItemAsync(broadcasterId, itemId, ct));
    }

    /// <summary>Purchase a catalog item as the authenticated caller, with the buyer's role level resolved server-side.</summary>
    [HttpPost("{itemId:guid}/purchase")]
    [RequireAction("economy:catalog:purchase")]
    public async Task<IActionResult> Purchase(
        string channelId,
        Guid itemId,
        [FromBody] PurchaseRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        // The buyer is the caller; the role level is resolved server-side — the body controls neither.
        Result<int> level = await roles.ResolveEffectiveLevelAsync(caller, broadcasterId, ct);
        if (level.IsFailure)
            return ResultResponse(level);
        PurchaseRequest bound = request with
        {
            ItemId = itemId,
            BuyerUserId = caller,
            RoleLevel = level.Value,
        };
        return ResultResponse(await catalog.PurchaseAsync(broadcasterId, bound, ct));
    }

    /// <summary>List the channel's catalog purchases, filtered and paginated.</summary>
    [HttpGet("purchases")]
    [RequireAction("economy:catalog:purchases:read")]
    [ProducesResponseType<PaginatedResponse<CatalogPurchaseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPurchases(
        string channelId,
        [FromQuery] PurchaseFilter filter,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<CatalogPurchaseDto>> result = await catalog.ListPurchasesAsync(
            broadcasterId,
            filter,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Refund a purchase, binding the acting refunder to the authenticated caller.</summary>
    [HttpPost("purchases/{purchaseId:long}/refund")]
    [RequireAction("economy:catalog:refund")]
    public async Task<IActionResult> Refund(
        string channelId,
        long purchaseId,
        [FromBody] RefundRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        RefundRequest bound = request with { ActorUserId = caller };
        return ResultResponse(
            await catalog.RefundPurchaseAsync(broadcasterId, purchaseId, bound, ct)
        );
    }

    private bool TryGetCaller(out Guid caller) => Guid.TryParse(currentUser.UserId, out caller);
}
