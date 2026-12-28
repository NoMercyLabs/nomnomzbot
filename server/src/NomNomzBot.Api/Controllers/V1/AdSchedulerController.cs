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
using NomNomzBot.Application.AdScheduler;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The channel's ad scheduler policy: when the bot snoozes the next ad (busy chat, a raid, a hype train) and,
/// with the streamer's opt-in, starts one in a quiet moment. It acts only while the channel is live.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels")]
[Tags("Stream")]
[StreamerSettings]
public class AdSchedulerController : BaseController
{
    private readonly IAdSchedulerPolicyService _policy;

    public AdSchedulerController(IAdSchedulerPolicyService policy)
    {
        _policy = policy;
    }

    /// <summary>The policy (off with default values until chosen), the live chat signal, the last decision, and which platforms can control ads.</summary>
    [HttpGet("{channelId}/ad-scheduler")]
    [Authorize]
    [RequireAction("ads:policy:read")]
    [ProducesResponseType<StatusResponseDto<AdSchedulerStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        return Ok(
            new StatusResponseDto<AdSchedulerStatusDto>
            {
                Data = await _policy.GetAsync(broadcasterId, ct),
            }
        );
    }

    /// <summary>Saves the whole policy. Full mode is refused without the opt-in, and out-of-range values are refused with the reason code. A save clears a blocking Twitch error.</summary>
    [HttpPut("{channelId}/ad-scheduler")]
    [Authorize]
    [RequireAction("ads:policy:manage")]
    [ProducesResponseType<StatusResponseDto<AdSchedulerStatusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(
        string channelId,
        [FromBody] AdSchedulerSettingsDto settings,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<AdSchedulerStatusDto> result = await _policy.UpdateAsync(
            broadcasterId,
            settings,
            ct
        );
        if (
            result.IsFailure
            && result.ErrorCode is not null
            && result.ErrorCode.StartsWith("ad_scheduler.")
        )
            return BadRequestResponse(result.ErrorMessage, result.ErrorCode);

        return ResultResponse(result);
    }
}
