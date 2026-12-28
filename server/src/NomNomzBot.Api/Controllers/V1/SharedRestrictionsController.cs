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
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The accounts a shared ban list or a network nuke restricted in this channel. Lifting one clears the same Twitch
/// flag a moderator can clear by hand, so it sits behind the same permission.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/moderation/shared-restrictions")]
[Authorize]
[Tags("Moderation")]
public class SharedRestrictionsController(
    ISharedRestrictionService restrictions,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>
    /// The accounts that are restricted here now, newest first, with who asked and when. Both are absent once the
    /// list is deleted, 90 days after it ended.
    /// </summary>
    [RequireAction("moderation:suspicioususer:read")]
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<SharedRestrictionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListSharedRestrictions(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return BadRequestResponse("Invalid channel id.");

        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<SharedRestrictionDto>> result = await restrictions.ListAsync(
            broadcaster,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Lift the restriction of one account here. No later shared list restricts it here again.</summary>
    [RequireAction("moderation:suspicioususer:write")]
    [NotDestructive(
        "A later list does not restrict the person here again, and a moderator can restrict by hand."
    )]
    [HttpDelete("{userId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> LiftSharedRestriction(
        string channelId,
        string userId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(currentUser.UserId, out Guid operatorUserId))
            return UnauthenticatedResponse();
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return BadRequestResponse("Invalid channel id.");

        Result result = await restrictions.LiftAsync(broadcaster, operatorUserId, userId, ct);
        return result.IsFailure ? ResultResponse(result) : NoContent();
    }
}
