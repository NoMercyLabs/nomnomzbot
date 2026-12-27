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
using NomNomzBot.Api.Hubs;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Sound.Services;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>The channel's master and TTS volume, applied by the bot so the balance is the same on every streaming PC.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/audio-mix")]
[Authorize]
[Tags("Sound")]
public sealed class AudioMixController : BaseController
{
    private readonly IChannelAudioMixService _service;
    private readonly ICurrentTenantService _currentTenant;
    private readonly IWidgetService _widgets;
    private readonly IWidgetNotifier _notifier;

    public AudioMixController(
        IChannelAudioMixService service,
        ICurrentTenantService currentTenant,
        IWidgetService widgets,
        IWidgetNotifier notifier
    )
    {
        _service = service;
        _currentTenant = currentTenant;
        _widgets = widgets;
        _notifier = notifier;
    }

    /// <summary>Read the channel's audio mix (the defaults and limits ride along, so the dashboard keeps no copy).</summary>
    [HttpGet]
    [RequireAction("sounds:read")]
    [ProducesResponseType<StatusResponseDto<ChannelAudioMixDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        Guid broadcasterId = _currentTenant.BroadcasterId ?? Guid.Empty;
        if (broadcasterId == Guid.Empty)
            return Unauthorized();

        Result<ChannelAudioMixDto> result = await _service.GetAsync(broadcasterId, ct);
        return ToResponse(result);
    }

    /// <summary>Set the channel's master and TTS volume (0 to 100 each).</summary>
    [HttpPut]
    [RequireAction("sounds:write")]
    [ProducesResponseType<StatusResponseDto<ChannelAudioMixDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Update(
        [FromBody] UpdateChannelAudioMixRequest request,
        CancellationToken ct
    )
    {
        Guid broadcasterId = _currentTenant.BroadcasterId ?? Guid.Empty;
        if (broadcasterId == Guid.Empty)
            return Unauthorized();

        Result<ChannelAudioMixDto> result = await _service.UpdateAsync(broadcasterId, request, ct);
        if (result.IsSuccess)
            await PushToOverlaysAsync(broadcasterId, ct);
        return ToResponse(result);
    }

    // Straight to the open pages, not as a saved widget setting: that would also resize the sources in OBS.
    private async Task PushToOverlaysAsync(Guid broadcasterId, CancellationToken ct)
    {
        IReadOnlyDictionary<Guid, Dictionary<string, object>> widgets =
            await _widgets.GetChannelVolumeWidgetSettingsAsync(broadcasterId, ct);
        foreach ((Guid widgetId, Dictionary<string, object> settings) in widgets)
            await _notifier.SendSettingsChangedAsync(
                broadcasterId.ToString(),
                widgetId.ToString(),
                new(widgetId.ToString(), settings),
                ct
            );
    }

    private IActionResult ToResponse(Result<ChannelAudioMixDto> result) =>
        result.IsSuccess switch
        {
            true => Ok(new StatusResponseDto<ChannelAudioMixDto> { Data = result.Value }),
            false => BadRequest(new StatusResponseDto<object> { Message = result.ErrorMessage }),
        };
}
