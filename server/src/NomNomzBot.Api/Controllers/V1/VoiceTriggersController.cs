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
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Voice triggers: spoken-word counters + overlay stickers. A streamer's voice-listener page (a real Chrome
/// tab running <c>webkitSpeechRecognition</c> — see <c>VoiceListenerPageController</c>) reports a heard word
/// through the separate anonymous <c>VoiceTriggerReportController</c>; this controller is the authenticated
/// management surface (list/create/update/delete), gated the same floor as <c>ChatTriggersController</c>.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/voice-triggers")]
[Authorize]
[Tags("VoiceTriggers")]
[StreamerSettings]
public class VoiceTriggersController : BaseController
{
    private readonly IVoiceTriggerService _triggers;
    private readonly IConfiguration _configuration;
    private readonly IVoiceListenerPresence _presence;

    public VoiceTriggersController(
        IVoiceTriggerService triggers,
        IConfiguration configuration,
        IVoiceListenerPresence presence
    )
    {
        _triggers = triggers;
        _configuration = configuration;
        _presence = presence;
    }

    /// <summary>Whether the channel's voice-listener tab is open now.</summary>
    [RequireAction("voicetriggers:read")]
    [HttpGet("listener-state")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    public IActionResult GetListenerState(string channelId)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return Ok(new StatusResponseDto<bool> { Data = _presence.IsOpen(broadcasterId) });
    }

    /// <summary>
    /// The streamer's voice-listener page link, ready to open in a real Chrome tab — same origin-resolution as
    /// every OBS overlay URL (<see cref="Api.Extensions.PublicOriginExtensions.ResolvePublicOrigin"/>), so a
    /// copied link works from wherever the operator actually reached the dashboard.
    /// </summary>
    [RequireAction("voicetriggers:read")]
    [HttpGet("listener-link")]
    [ProducesResponseType<StatusResponseDto<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetListenerLink(string channelId, CancellationToken ct)
    {
        Result<string> token = await _triggers.GetOverlayTokenAsync(channelId, ct);
        if (token.IsFailure)
            return ResultResponse(token);

        string origin = Request.ResolvePublicOrigin(_configuration);
        string url = $"{origin}/voice-listener?token={Uri.EscapeDataString(token.Value)}";
        return Ok(new StatusResponseDto<string> { Data = url });
    }

    /// <summary>List the channel's voice triggers, with their live counts.</summary>
    [RequireAction("voicetriggers:read")]
    [HttpGet]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<VoiceTriggerDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListTriggers(string channelId, CancellationToken ct)
    {
        Result<IReadOnlyList<VoiceTriggerDto>> result = await _triggers.ListAsync(channelId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<IReadOnlyList<VoiceTriggerDto>> { Data = result.Value });
    }

    /// <summary>Create a voice trigger. <c>StartingCount</c> seeds the live count once, at creation.</summary>
    [RequireAction("voicetriggers:write")]
    [HttpPost]
    [ProducesResponseType<StatusResponseDto<VoiceTriggerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateTrigger(
        string channelId,
        [FromBody] CreateVoiceTriggerRequest request,
        CancellationToken ct
    ) => ResultResponse(await _triggers.CreateAsync(channelId, request, ct));

    /// <summary>Update a voice trigger (partial — absent fields stay unchanged).</summary>
    [RequireAction("voicetriggers:write")]
    [HttpPatch("{triggerId:guid}")]
    [ProducesResponseType<StatusResponseDto<VoiceTriggerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateTrigger(
        string channelId,
        Guid triggerId,
        [FromBody] UpdateVoiceTriggerRequest request,
        CancellationToken ct
    ) => ResultResponse(await _triggers.UpdateAsync(channelId, triggerId, request, ct));

    /// <summary>Delete a voice trigger.</summary>
    [RequireAction("voicetriggers:write")]
    [NotDestructive(
        "Deletes one VoiceTrigger row; the sticker it referenced (ChannelAsset) is untouched, and no other entity carries a VoiceTriggerId FK."
    )]
    [HttpDelete("{triggerId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteTrigger(
        string channelId,
        Guid triggerId,
        CancellationToken ct
    )
    {
        Result result = await _triggers.DeleteAsync(channelId, triggerId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }
}
