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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Domain.Platform.Events;
using NomNomzBot.Domain.Platform.Interfaces;
using NomNomzBot.Infrastructure.Moderation.ViewerContentPurge;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The channel's choice for what a timeout takes off the stream: queued songs, speech lines, media share
/// requests and redemptions of the timed-out viewer. A ban always removes them; this only covers timeouts.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/moderation/content-purge")]
[Authorize]
[StreamerSettings]
[Tags("Moderation")]
public class ViewerContentPurgeController(ViewerContentPurgeSettings settings, IEventBus eventBus)
    : BaseController
{
    /// <summary>Whether a timeout also removes the viewer's content in this channel. Off when never set.</summary>
    [RequireAction("moderation:escalation:read")]
    [HttpGet]
    [ProducesResponseType<StatusResponseDto<ViewerContentPurgeSettingsDto>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> Get(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));

        return ResultResponse(
            Result.Success(
                new ViewerContentPurgeSettingsDto(
                    await settings.PurgeOnTimeoutAsync(broadcaster, ct)
                )
            )
        );
    }

    /// <summary>Turns the content removal on timeouts on or off for this channel. LeadModerator tier.</summary>
    [RequireAction("moderation:escalation:write")]
    [HttpPut]
    [ProducesResponseType<StatusResponseDto<ViewerContentPurgeSettingsDto>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> Put(
        string channelId,
        [FromBody] ViewerContentPurgeSettingsDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcaster))
            return ResultResponse(Result.Failure("Invalid channel id.", "VALIDATION_FAILED"));

        await settings.SetPurgeOnTimeoutAsync(broadcaster, request.PurgeOnTimeout, ct);
        await eventBus.PublishAsync(
            new ChannelConfigChangedEvent
            {
                BroadcasterId = broadcaster,
                Domain = "content-purge",
                Action = "updated",
            },
            ct
        );
        return ResultResponse(Result.Success(request));
    }
}
