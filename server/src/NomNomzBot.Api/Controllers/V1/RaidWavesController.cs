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
/// Shows and undoes what the raid defence did to a wave of strangers. It lifts the same Twitch flag a moderator
/// can clear by hand, so it sits behind the same permission.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/moderation/raid-waves")]
[Authorize]
[Tags("Moderation")]
public class RaidWavesController(
    IRaidDefenceService raidDefence,
    IRaidWaveReviewService raidWaves,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>
    /// The raid waves a person still has to look at, newest first: the accounts the bot holds back, or the ones it
    /// saw in the last day when it only watched.
    /// </summary>
    [RequireAction("moderation:suspicioususer:write")]
    [HttpGet]
    [ProducesResponseType<StatusResponseDto<List<RaidWaveReviewDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListWaves(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return BadRequestResponse("Invalid channel id.");

        List<RaidWaveReviewDto> waves = await raidWaves.ListAsync(broadcaster, ct);
        return Ok(new StatusResponseDto<List<RaidWaveReviewDto>> { Data = waves });
    }

    /// <summary>Release every account the bot holds back in this raid wave. Returns how many were released.</summary>
    [RequireAction("moderation:suspicioususer:write")]
    [HttpPost("{waveId}/release")]
    [ProducesResponseType<StatusResponseDto<int>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ReleaseWave(
        string channelId,
        Guid waveId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return BadRequestResponse("Invalid channel id.");

        Result<int> result = await raidDefence.ReleaseAllAsync(
            broadcaster,
            waveId,
            AuditActorId(currentUser),
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Release one account the bot holds back in this raid wave.</summary>
    [RequireAction("moderation:suspicioususer:write")]
    [HttpPost("{waveId}/members/{platformUserId}/release")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ReleaseMember(
        string channelId,
        Guid waveId,
        string platformUserId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return BadRequestResponse("Invalid channel id.");

        Result result = await raidDefence.ReleaseAsync(
            broadcaster,
            waveId,
            platformUserId,
            AuditActorId(currentUser),
            ct
        );
        return result.IsFailure ? ResultResponse(result) : NoContent();
    }
}
