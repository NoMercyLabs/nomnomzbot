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
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>The guide in which a streamer picks who speaks in chat: their own bot, the shared one, or their own account.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/bot")]
[Authorize]
[Tags("Channel Bot")]
public class ChannelBotSetupController(
    IChannelBotSetupService setup,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>Who speaks in this channel, what the streamer may choose, and whether the bot is a moderator.</summary>
    [HttpGet("setup")]
    [RequireAction("channelbot:read")]
    [ProducesResponseType<StatusResponseDto<ChannelBotSetupDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSetup(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<ChannelBotSetupDto> result = await setup.GetAsync(broadcasterId, ct);
        return ResultResponse(result);
    }

    /// <summary>Picks the shared bot or the streamer's own account, or takes the bot out of chat.</summary>
    [HttpPut("choice")]
    [RequireAction("channelbot:connect")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Choose(
        string channelId,
        [FromBody] ChooseBotDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result result = await setup.ChooseAsync(broadcasterId, request.Choice, ct);
        return ResultResponse(result);
    }

    /// <summary>Sends one friendly line in chat as the channel's own bot, so the streamer sees that it works.</summary>
    [HttpPost("hello")]
    [RequireAction("channelbot:connect")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> SayHello(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!Guid.TryParse(currentUser.UserId, out Guid callerId))
            return UnauthenticatedResponse();

        Result result = await setup.SayHelloAsync(callerId, broadcasterId, ct);
        return ResultResponse(result);
    }
}
