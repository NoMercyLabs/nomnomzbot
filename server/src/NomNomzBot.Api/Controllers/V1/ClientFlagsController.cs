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
using NomNomzBot.Application.Abstractions.Platform;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Tells the dashboard which client-visible platform flags are on for a channel.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId:guid}/client-flags")]
[Authorize]
[Tags("Client flags")]
public class ClientFlagsController : BaseController
{
    private readonly IFeatureFlagService _flags;

    public ClientFlagsController(IFeatureFlagService flags)
    {
        _flags = flags;
    }

    /// <summary>List every client-visible flag with its state for the channel. An undefined flag is off.</summary>
    [StreamerSettings]
    [HttpGet]
    [RequireAction("feature:read")]
    [ProducesResponseType<StatusResponseDto<List<ClientFlagDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetClientFlags(Guid channelId, CancellationToken ct)
    {
        List<ClientFlagDto> flags = [];
        foreach (string key in ClientVisibleFlags.Keys)
            flags.Add(new(key, await _flags.IsEnabledForAsync(key, channelId, ct)));
        return Ok(new StatusResponseDto<List<ClientFlagDto>> { Data = flags });
    }
}
