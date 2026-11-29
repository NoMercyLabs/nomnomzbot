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
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The signed-in user's one switch for every channel they moderate: may the bot remove spam there in their name.
/// Self-scoped: [Authorize] only, no [RequireAction]; both routes read and write only the caller's own choice.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/users/me/own-name-spam-removal")]
[Authorize]
[Tags("Users")]
public sealed class OwnNameSpamRemovalController : BaseController
{
    private readonly IOwnNameSpamRemovalService _removal;
    private readonly ICurrentUserService _currentUser;

    public OwnNameSpamRemovalController(
        IOwnNameSpamRemovalService removal,
        ICurrentUserService currentUser
    )
    {
        _removal = removal;
        _currentUser = currentUser;
    }

    /// <summary>The caller's account-wide switch.</summary>
    [HttpGet]
    [ProducesResponseType<StatusResponseDto<OwnNameSpamRemovalEverywhereDto>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid userId))
            return UnauthenticatedResponse();

        Result<OwnNameSpamRemovalEverywhereDto> result = await _removal.GetEverywhereAsync(
            userId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Turns the caller's account-wide switch on or off. A support session is refused.</summary>
    [HttpPut]
    [ProducesResponseType<StatusResponseDto<OwnNameSpamRemovalEverywhereDto>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> Set(
        [FromBody] OwnNameSpamRemovalRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(_currentUser.UserId, out Guid userId))
            return UnauthenticatedResponse();

        Result<OwnNameSpamRemovalEverywhereDto> result = await _removal.SetEverywhereAsync(
            userId,
            request.Enabled,
            ct
        );
        return ResultResponse(result);
    }
}
