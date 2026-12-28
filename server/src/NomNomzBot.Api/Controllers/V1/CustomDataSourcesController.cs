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
using NomNomzBot.Application.CustomEvents.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Manages custom data sources for dynamic event integration.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/custom-data-sources")]
[Authorize]
[Tags("CustomEvents")]
[StreamerSettings]
public sealed class CustomDataSourcesController : BaseController
{
    private readonly ICustomDataSourceService _service;
    private readonly ICurrentUserService _currentUser;
    private readonly ICurrentTenantService _currentTenant;

    public CustomDataSourcesController(
        ICustomDataSourceService service,
        ICurrentUserService currentUser,
        ICurrentTenantService currentTenant
    )
    {
        _service = service;
        _currentUser = currentUser;
        _currentTenant = currentTenant;
    }

    private bool TryGetIds(out Guid broadcasterId, out Guid userId)
    {
        broadcasterId = _currentTenant.BroadcasterId ?? Guid.Empty;
        if (broadcasterId == Guid.Empty || !Guid.TryParse(_currentUser.UserId, out userId))
        {
            userId = Guid.Empty;
            return false;
        }
        return true;
    }

    // ── GET /custom-data-sources ─────────────────────────────────────────────

    /// <summary>List all custom data sources for the channel, paginated.</summary>
    [HttpGet]
    [RequireAction("customdata:read")]
    [ProducesResponseType<PaginatedResponse<CustomDataSourceDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] PageRequestDto pagination,
        CancellationToken ct
    )
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result<PagedList<CustomDataSourceDto>> result = await _service.ListAsync(
            broadcasterId,
            new(pagination.Page, pagination.Take),
            ct
        );

        if (!result.IsSuccess)
            return BadRequest(new StatusResponseDto<object> { Message = result.ErrorMessage });

        PagedList<CustomDataSourceDto> page = result.Value;
        return Ok(
            new PaginatedResponse<CustomDataSourceDto>
            {
                Data = page.Items,
                Total = page.TotalCount,
                HasMore = page.HasNextPage,
            }
        );
    }

    // ── GET /custom-data-sources/search ──────────────────────────────────────

    /// <summary>Autocomplete search over the channel's custom data sources by name or display name.</summary>
    [HttpGet("search")]
    [RequireAction("customdata:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<CustomDataSourceOptionDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> Search(
        [FromQuery] string? q,
        [FromQuery] int? limit,
        CancellationToken ct
    )
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result<IReadOnlyList<CustomDataSourceOptionDto>> result = await _service.SearchAsync(
            broadcasterId,
            q,
            limit ?? 20,
            ct
        );

        return result.IsSuccess switch
        {
            true => Ok(
                new StatusResponseDto<IReadOnlyList<CustomDataSourceOptionDto>>
                {
                    Data = result.Value,
                }
            ),
            false => BadRequest(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── GET /custom-data-sources/presets ────────────────────────────────────

    /// <summary>List available custom data source presets.</summary>
    [HttpGet("presets")]
    [RequireAction("customdata:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<CustomDataSourcePresetDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListPresets(CancellationToken ct)
    {
        Result<IReadOnlyList<CustomDataSourcePresetDto>> result = await _service.ListPresetsAsync(
            ct
        );

        return result.IsSuccess switch
        {
            true => Ok(
                new StatusResponseDto<IReadOnlyList<CustomDataSourcePresetDto>>
                {
                    Data = result.Value,
                }
            ),
            false => Problem(result.ErrorMessage ?? "Failed to list presets", statusCode: 500),
        };
    }

    // ── GET /custom-data-sources/{id} ────────────────────────────────────────

    /// <summary>Retrieve a custom data source by ID.</summary>
    [HttpGet("{id:guid}")]
    [RequireAction("customdata:read")]
    [ProducesResponseType<StatusResponseDto<CustomDataSourceDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result<CustomDataSourceDto> result = await _service.GetAsync(broadcasterId, id, ct);
        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<CustomDataSourceDto> { Data = result.Value }),
            false => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── POST /custom-data-sources ────────────────────────────────────────────

    /// <summary>Create a new custom data source.</summary>
    [HttpPost]
    [RequireAction("customdata:write")]
    [ProducesResponseType<StatusResponseDto<CustomDataSourceDto>>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        [FromBody] UpsertCustomDataSourceRequest request,
        CancellationToken ct
    )
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid userId))
            return Unauthorized();

        Result<CustomDataSourceDto> result = await _service.CreateAsync(
            broadcasterId,
            userId,
            request,
            ct
        );

        return result.IsSuccess switch
        {
            true => CreatedAtAction(
                nameof(Get),
                new { id = result.Value.Id },
                new StatusResponseDto<CustomDataSourceDto> { Data = result.Value }
            ),
            false => BadRequest(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── PUT /custom-data-sources/{id} ────────────────────────────────────────

    /// <summary>Update an existing custom data source.</summary>
    [HttpPut("{id:guid}")]
    [RequireAction("customdata:write")]
    [ProducesResponseType<StatusResponseDto<CustomDataSourceDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpsertCustomDataSourceRequest request,
        CancellationToken ct
    )
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid userId))
            return Unauthorized();

        Result<CustomDataSourceDto> result = await _service.UpdateAsync(
            broadcasterId,
            id,
            userId,
            request,
            ct
        );

        if (!result.IsSuccess)
        {
            return result.ErrorMessage!.Contains("NOT_FOUND") switch
            {
                true => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
                false => BadRequest(
                    new StatusResponseDto<object> { Message = result.ErrorMessage }
                ),
            };
        }

        return Ok(new StatusResponseDto<CustomDataSourceDto> { Data = result.Value });
    }

    // ── DELETE /custom-data-sources/{id} ─────────────────────────────────────

    /// <summary>
    /// Real, counted blast radius for deleting this custom data source (S-CONSEQ). The dashboard MUST call this and render the
    /// result before the confirm can proceed.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("{id:guid}/blast-radius")]
    [RequireAction("customdata:write")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDeleteBlastRadius(Guid id, CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result<BlastRadiusDto> result = await _service.GetDeleteBlastRadiusAsync(
            broadcasterId,
            id,
            ct
        );
        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<BlastRadiusDto> { Data = result.Value }),
            false => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    /// <summary>Delete a custom data source. The confirm step calls <see cref="GetDeleteBlastRadius"/> first
    /// and shows the counted dependents before this runs.</summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{id:guid}")]
    [RequireAction("customdata:write")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid userId))
            return Unauthorized();

        Result result = await _service.DeleteAsync(broadcasterId, id, userId, ct);

        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<bool> { Data = true }),
            false => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
    }

    // ── POST /custom-data-sources/{id}/test ──────────────────────────────────

    /// <summary>Test a custom data source with sample payload.</summary>
    [HttpPost("{id:guid}/test")]
    [RequireAction("customdata:write")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Test(
        Guid id,
        [FromBody] TestCustomDataSourceRequest request,
        CancellationToken ct
    )
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result result = await _service.TestAsync(broadcasterId, id, request.SamplePayload, ct);

        return result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<bool> { Data = true }),
            false => BadRequest(
                new StatusResponseDto<object>
                {
                    Message = result.ErrorMessage,
                    Code = result.ErrorCode,
                }
            ),
        };
    }

    // ── POST /custom-data-sources/{id}/test-fetch ────────────────────────────

    /// <summary>
    /// One-off GET against the source's configured endpoint — lets the operator see the real returned JSON shape
    /// and pick a key instead of typing a JSONPath blind.
    /// </summary>
    [HttpPost("{id:guid}/test-fetch")]
    [RequireAction("customdata:write")]
    [ProducesResponseType<StatusResponseDto<CustomDataSourceTestFetchDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> TestFetch(Guid id, CancellationToken ct)
    {
        if (!TryGetIds(out Guid broadcasterId, out Guid _))
            return Unauthorized();

        Result<CustomDataSourceTestFetchDto> result = await _service.TestFetchAsync(
            broadcasterId,
            id,
            ct
        );

        if (!result.IsSuccess)
        {
            return (result.ErrorMessage == "Custom data source not found.") switch
            {
                true => NotFound(new StatusResponseDto<object> { Message = result.ErrorMessage }),
                false => BadRequest(
                    new StatusResponseDto<object> { Message = result.ErrorMessage }
                ),
            };
        }

        return Ok(new StatusResponseDto<CustomDataSourceTestFetchDto> { Data = result.Value });
    }
}

// ── Request shapes ────────────────────────────────────────────────────────────

public sealed record TestCustomDataSourceRequest(string SamplePayload);
