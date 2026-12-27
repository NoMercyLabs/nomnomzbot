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
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Where a person who just signed in belongs. Self-scoped: it only ever reads and writes the caller.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/auth/arrival")]
[Authorize]
[AllowSuspendedTenant]
[Tags("Auth")]
public class ArrivalController(IArrivalService arrivals) : BaseController
{
    /// <summary>Tells who signed in, whether the bot knows them, and the channels they can work on.</summary>
    [HttpGet]
    [ProducesResponseType<StatusResponseDto<ArrivalDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetArrival(CancellationToken ct)
    {
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();

        return ResultResponse(await arrivals.GetAsync(caller, ct));
    }

    /// <summary>Stores what the person came to do. It picks their first page and gives no right.</summary>
    [HttpPut]
    [ProducesResponseType<StatusResponseDto<ArrivalDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetArrivalIntent(
        [FromBody] SetArrivalIntentRequest request,
        CancellationToken ct
    )
    {
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();

        return ResultResponse(await arrivals.SetIntentAsync(caller, request.Intent, ct));
    }

    private bool TryGetCaller(out Guid caller) =>
        Guid.TryParse(
            User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? User.FindFirst("sub")?.Value,
            out caller
        );
}
