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
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The signed road in from another server (identity-access.md, "Handshake and signed transport"). No user login:
/// the envelope signature, checked against the key of a trusted peer, is the proof. Every refusal answers with
/// its own status and only the reason code, and nothing is journaled on any refusal.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/federation/inbound")]
[AllowAnonymous]
[Tags("Federation")]
[EnableRateLimiting(RateLimitPolicyNames.Anonymous)]
public class FederationInboundController(IFederationInboundReceiver receiver) : ControllerBase
{
    private const int MaxBodyBytes = 64 * 1024;

    /// <summary>Receive one signed federation envelope from a peer server.</summary>
    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    [ProducesResponseType<FederationInboundOutcome>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<FederationRefusal>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<FederationRefusal>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<FederationRefusal>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<FederationRefusal>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<FederationRefusal>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Receive(
        [FromHeader(Name = FederationHeaders.Instance)] string? instanceId,
        [FromHeader(Name = FederationHeaders.KeyId)] string? keyId,
        [FromHeader(Name = FederationHeaders.Algorithm)] string? algorithm,
        [FromHeader(Name = FederationHeaders.Signature)] string? signature,
        [FromBody] FederationEventEnvelope envelope,
        CancellationToken ct
    )
    {
        Result<FederationInboundOutcome> result = await receiver.ReceiveAsync(
            new(instanceId, keyId, algorithm, signature, envelope),
            ct
        );
        if (result.IsSuccess)
            return StatusCode(StatusCodes.Status202Accepted, result.Value);

        string reason = result.ErrorCode ?? "signature_invalid";
        return StatusCode(StatusFor(reason), new FederationRefusal(reason));
    }

    private static int StatusFor(string reason) =>
        reason switch
        {
            "peer_untrusted" or "no_opt_in" => StatusCodes.Status403Forbidden,
            "replay" => StatusCodes.Status409Conflict,
            "schema_invalid" => StatusCodes.Status422UnprocessableEntity,
            "RATE_LIMITED" => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status401Unauthorized,
        };
}
