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

using System.Security.Claims;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Makes the channel of the person who just signed in. Self-scoped: it takes no other person.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth/arrival/channel")]
[Authorize]
[EnableRateLimiting("auth")]
[Tags("Auth")]
public class ArrivalChannelController(IArrivalChannelService channels) : BaseController
{
    /// <summary>
    /// Makes the caller's channel on the platform they signed in with, once, and answers their arrival. 409
    /// <c>STREAMER_PERMISSIONS_NEEDED</c> asks for the sign-in with <c>role=broadcaster</c> first.
    /// </summary>
    [HttpPost]
    [ProducesResponseType<StatusResponseDto<ArrivalDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateArrivalChannel(CancellationToken ct)
    {
        string? subject =
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value;
        if (!Guid.TryParse(subject, out Guid caller))
            return UnauthenticatedResponse();

        return ResultResponse(await channels.CreateAsync(caller, ct));
    }
}
