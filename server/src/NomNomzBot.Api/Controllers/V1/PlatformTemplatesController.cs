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
using Microsoft.AspNetCore.RateLimiting;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.PlatformContent;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The channel side of platform templates: browse the published catalogue for one kind (event responses,
/// timers, …) and install a copy into this channel. Install is gated in the service by the kind's own
/// write action key (e.g. <c>eventresponses:write</c>) in the target channel.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/platform-templates")]
[Authorize]
[Tags("PlatformTemplates")]
[StreamerSettings]
public class PlatformTemplatesController(
    IPlatformTemplateCatalogService templates,
    IPlatformTemplateUpdateService updates,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>This channel's installed copies of one kind whose template has a newer published version.</summary>
    [HttpGet("updates")]
    [RequireAction("dashboard:read")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<PlatformTemplateUpdateDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListUpdates(
        string channelId,
        [FromQuery] string kind,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await updates.ListAsync(broadcasterId, kind, ct));
    }

    /// <summary>
    /// Rewrite one installed copy from its template's current published version. Replaces the channel's own
    /// edits to that copy; gated in the service by the kind's write key.
    /// </summary>
    [HttpPost("{definitionId:guid}/copies/{rowId:guid}/update")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<PlatformTemplateUpdateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApplyUpdate(
        string channelId,
        Guid definitionId,
        Guid rowId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!Guid.TryParse(currentUser.UserId, out Guid caller))
            return UnauthenticatedResponse();

        return ResultResponse(
            await updates.ApplyAsync(caller, broadcasterId, definitionId, rowId, ct)
        );
    }

    [HttpGet]
    [RequireAction("dashboard:read")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [ProducesResponseType<PaginatedResponse<PlatformTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        string channelId,
        [FromQuery] string kind,
        [FromQuery] PageRequestDto page,
        CancellationToken ct
    )
    {
        Result<PagedList<PlatformTemplateDto>> result = await templates.ListAsync(
            kind,
            page.Page,
            page.Take,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, page);
    }

    [HttpPost("{definitionId:guid}/install")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<InstalledPlatformTemplateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Install(
        string channelId,
        Guid definitionId,
        [FromBody] InstallPlatformTemplateRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!Guid.TryParse(currentUser.UserId, out Guid caller))
            return UnauthenticatedResponse();

        return ResultResponse(
            await templates.InstallAsync(caller, broadcasterId, definitionId, request, ct)
        );
    }
}
