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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;

namespace NomNomzBot.Api.Controllers;

/// <summary>
/// The hosted server as meeting place for two servers' handshake, the way it pairs a Stream Deck. Servers call
/// it, not people: no user login; each descriptor carries its own signature. Off the hosted server every route
/// answers 404.
/// </summary>
[ApiController]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[EnableRateLimiting(RateLimitPolicyNames.Anonymous)]
public class FederationHandshakeOriginController(IFederationHandshakeOriginService origin)
    : ControllerBase
{
    private const int MaxBodyBytes = 16 * 1024;

    /// <summary>Server A offers its signed descriptor and gets a code to share.</summary>
    [HttpPost(FederationHandshakeRoutes.Init)]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Init(
        [FromBody] SignedFederationDescriptor offer,
        CancellationToken ct
    ) => Answer(await origin.InitAsync(offer, ct));

    /// <summary>Server B joins with the shared code and gets server A's descriptor.</summary>
    [HttpPost(FederationHandshakeRoutes.Accept)]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Accept(
        [FromBody] FederationHandshakeAcceptRequest request,
        CancellationToken ct
    )
    {
        string clientKey = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return Answer(await origin.AcceptAsync(request, clientKey, ct));
    }

    /// <summary>Server A collects server B's descriptor once B joined.</summary>
    [HttpPost(FederationHandshakeRoutes.Poll)]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Poll(
        [FromBody] FederationHandshakePollRequest request,
        CancellationToken ct
    ) => Answer(await origin.PollAsync(request.HandshakeCode, ct));

    private IActionResult Answer<T>(Result<T> result)
    {
        if (result.IsSuccess)
            return Ok(result.Value);
        string reason = result.ErrorCode ?? "VALIDATION_ERROR";
        return StatusCode(StatusFor(reason), new FederationRefusal(reason));
    }

    private static int StatusFor(string reason) =>
        reason switch
        {
            "NOT_FOUND" => StatusCodes.Status404NotFound,
            "UNAUTHENTICATED" or "signature_invalid" or "algorithm_unsupported" or "replay" =>
                StatusCodes.Status401Unauthorized,
            "RATE_LIMITED" => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status400BadRequest,
        };
}
