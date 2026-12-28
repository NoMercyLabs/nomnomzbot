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
using NomNomzBot.Application.Giveaways.Dtos;
using NomNomzBot.Application.Giveaways.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Giveaway campaigns (giveaways.md §6): CRUD + the open/close/draw/redraw lifecycle + winner history.
/// Gate 1 is <c>[Authorize]</c> + tenant resolution; Gate 2 floors read/write at Moderator
/// (<c>giveaways:read</c> / <c>giveaways:write</c>) — the broadcaster-only code reveal lives on the
/// code-pools controller (<c>giveaways:codes:read</c>).
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/giveaways")]
[Authorize]
[Tags("Giveaways")]
[StreamerSettings]
public class GiveawaysController : BaseController
{
    private readonly IGiveawayService _giveaways;
    private readonly ICurrentTenantService _tenant;

    public GiveawaysController(IGiveawayService giveaways, ICurrentTenantService tenant)
    {
        _giveaways = giveaways;
        _tenant = tenant;
    }

    /// <summary>List the channel's giveaways (non-archived by default; ?status= filters).</summary>
    [RequireAction("giveaways:read")]
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<GiveawayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] string? status,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");

        Result<PagedList<GiveawayDto>> result = await _giveaways.ListAsync(
            broadcasterId,
            new(status),
            new(request.Page, request.Take, request.Sort, request.Order),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Create a giveaway (draft).</summary>
    [RequireAction("giveaways:write")]
    [HttpPost]
    [ProducesResponseType<StatusResponseDto<GiveawayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(
        [FromBody] UpsertGiveawayRequest request,
        CancellationToken ct
    )
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.CreateAsync(broadcasterId, request, ct));
    }

    /// <summary>Read one giveaway with its live entry count.</summary>
    [RequireAction("giveaways:read")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType<StatusResponseDto<GiveawayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.GetAsync(broadcasterId, id, ct));
    }

    /// <summary>Update a draft/closed giveaway's configuration.</summary>
    [RequireAction("giveaways:write")]
    [HttpPut("{id:guid}")]
    [ProducesResponseType<StatusResponseDto<GiveawayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpsertGiveawayRequest request,
        CancellationToken ct
    )
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.UpdateAsync(broadcasterId, id, request, ct));
    }

    /// <summary>
    /// Real, counted blast radius for deleting this giveaway (S-CONSEQ). The dashboard MUST call this and render the
    /// result before the confirm can proceed.
    /// </summary>
    [RequireAction("giveaways:read")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("{id:guid}/blast-radius")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeleteBlastRadius(Guid id, CancellationToken ct)
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.GetDeleteBlastRadiusAsync(broadcasterId, id, ct));
    }

    /// <summary>Soft-delete a giveaway. The confirm step calls <see cref="GetDeleteBlastRadius"/> first and
    /// shows the counted dependents before this runs.</summary>
    [RequireAction("giveaways:write")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.DeleteAsync(broadcasterId, id, ct));
    }

    /// <summary>Open for entries — one active giveaway per channel.</summary>
    [RequireAction("giveaways:write")]
    [HttpPost("{id:guid}/open")]
    [ProducesResponseType<StatusResponseDto<GiveawayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Open(Guid id, CancellationToken ct)
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.OpenAsync(broadcasterId, id, ct));
    }

    /// <summary>Stop accepting entries (the giveaway stays drawable).</summary>
    [RequireAction("giveaways:write")]
    [HttpPost("{id:guid}/close")]
    [ProducesResponseType<StatusResponseDto<GiveawayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Close(Guid id, CancellationToken ct)
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.CloseAsync(broadcasterId, id, ct));
    }

    /// <summary>Draw the winners (weighted CSPRNG) and fulfill per the prize mode.</summary>
    [RequireAction("giveaways:write")]
    [HttpPost("{id:guid}/draw")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<GiveawayWinnerDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> Draw(Guid id, CancellationToken ct)
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.DrawAsync(broadcasterId, id, ct));
    }

    /// <summary>Replace one winner (forfeit/no-show) with a fresh draw.</summary>
    [RequireAction("giveaways:write")]
    [HttpPost("{id:guid}/winners/{winnerId:guid}/redraw")]
    [ProducesResponseType<StatusResponseDto<GiveawayWinnerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Redraw(Guid id, Guid winnerId, CancellationToken ct)
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");
        return ResultResponse(await _giveaways.RedrawAsync(broadcasterId, id, winnerId, ct));
    }

    /// <summary>Entries so far, newest first, paginated — lets a broadcaster inspect who's entered before drawing.</summary>
    [RequireAction("giveaways:read")]
    [HttpGet("{id:guid}/entries")]
    [ProducesResponseType<PaginatedResponse<GiveawayEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Entries(
        Guid id,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");

        Result<PagedList<GiveawayEntryDto>> result = await _giveaways.GetEntriesAsync(
            broadcasterId,
            id,
            new(request.Page, request.Take, request.Sort, request.Order),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Winner history (append-only), paginated.</summary>
    [RequireAction("giveaways:read")]
    [HttpGet("{id:guid}/winners")]
    [ProducesResponseType<PaginatedResponse<GiveawayWinnerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Winners(
        Guid id,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (_tenant.BroadcasterId is not { } broadcasterId)
            return UnauthenticatedResponse("No tenant resolved.");

        Result<PagedList<GiveawayWinnerDto>> result = await _giveaways.GetWinnersAsync(
            broadcasterId,
            id,
            new(request.Page, request.Take, request.Sort, request.Order),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }
}
