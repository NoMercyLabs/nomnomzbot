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
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Alerts.Dtos;
using NomNomzBot.Application.Alerts.Services;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Per-event-type automated response configuration (follow, subscribe, raid, and more) for a
/// channel — the dashboard operator's event responses page.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/event-responses")]
[Authorize]
[Tags("EventResponses")]
public class EventResponsesController : BaseController
{
    private readonly IEventResponseService _eventResponseService;
    private readonly IWidgetService _widgetService;
    private readonly IAlertQueueService _alertQueue;
    private readonly IEventResponseTestService _eventResponseTest;
    private readonly ICurrentUserService _currentUser;

    public EventResponsesController(
        IEventResponseService eventResponseService,
        IWidgetService widgetService,
        IAlertQueueService alertQueue,
        IEventResponseTestService eventResponseTest,
        ICurrentUserService currentUser
    )
    {
        _eventResponseService = eventResponseService;
        _widgetService = widgetService;
        _alertQueue = alertQueue;
        _eventResponseTest = eventResponseTest;
        _currentUser = currentUser;
    }

    /// <summary>
    /// The channel's auto-provisioned alert overlay (widgets-overlays.md §1.2): get-or-creates the system
    /// <c>alerts</c> widget for this channel (never a gallery browse/install) and returns its OBS
    /// browser-source URL plus when it last reported running. A fresh channel gets a working URL on the
    /// first call — no widget install required.
    /// </summary>
    [StreamerSettings]
    [RequireAction("eventresponses:read")]
    [HttpGet("overlay")]
    [ProducesResponseType<StatusResponseDto<AlertOverlayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOverlay(string channelId, CancellationToken ct)
    {
        Result<WidgetDetail> result = await _widgetService.EnsureSystemWidgetAsync(
            channelId,
            "alerts",
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(
            new StatusResponseDto<AlertOverlayDto>
            {
                Data = new(result.Value.OverlayUrl ?? string.Empty, result.Value.LastRanAt),
            }
        );
    }

    /// <summary>
    /// The channel's single cross-platform alert queue (widgets-overlays.md §1.2) — every follow/sub/raid/
    /// supporter event, in order, attributed to the platform or integration that produced it, whether or not
    /// any widget is installed. <see cref="AlertQueueDto.OverlayConnected"/> is read live from the presence
    /// registry, never inferred from the entries themselves, so the dashboard can show "not connected"
    /// honestly even when every entry is otherwise healthy.
    /// </summary>
    [StreamerSettings]
    [RequireAction("eventresponses:read")]
    [HttpGet("alert-queue")]
    [ProducesResponseType<StatusResponseDto<AlertQueueDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAlertQueue(
        string channelId,
        [FromQuery] int limit,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return ResultResponse(Errors.ChannelNotFound<AlertQueueDto>(channelId));
        Result<AlertQueueDto> result = await _alertQueue.GetQueueAsync(
            broadcasterId,
            limit > 0 ? limit : 50,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<AlertQueueDto> { Data = result.Value });
    }

    /// <summary>List the channel's configured event responses, paginated, for the dashboard's event responses page.</summary>
    [StreamerSettings]
    [RequireAction("eventresponses:read")]
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<EventResponseListItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListEventResponses(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<EventResponseListItem>> result = await _eventResponseService.ListAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>
    /// The event-response preset catalog: every configurable event type with its ready-to-use default
    /// template and the exact template variables that event seeds — the dashboard pre-fills the message
    /// input from this instead of presenting an empty field.
    /// </summary>
    [StreamerSettings]
    [RequireAction("eventresponses:read")]
    [HttpGet("catalog")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<EventResponsePresetDto>>>(
        StatusCodes.Status200OK
    )]
    public IActionResult GetCatalog() =>
        Ok(
            new StatusResponseDto<IReadOnlyList<EventResponsePresetDto>>
            {
                Data = EventResponsePresetCatalog.Presets,
            }
        );

    /// <summary>Get the configured response for a single event type.</summary>
    [StreamerSettings]
    [RequireAction("eventresponses:read")]
    [HttpGet("{eventType}")]
    [ProducesResponseType<StatusResponseDto<EventResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetEventResponse(
        string channelId,
        string eventType,
        CancellationToken ct
    )
    {
        Result<EventResponseDto> result = await _eventResponseService.GetByEventTypeAsync(
            channelId,
            eventType,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Create or replace the response configured for an event type.</summary>
    [StreamerSettings]
    [RequireAction("eventresponses:write")]
    [HttpPut("{eventType}")]
    [ProducesResponseType<StatusResponseDto<EventResponseDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpsertEventResponse(
        string channelId,
        string eventType,
        [FromBody] UpdateEventResponseDto request,
        CancellationToken ct
    )
    {
        Result<EventResponseDto> result = await _eventResponseService.UpsertAsync(
            channelId,
            eventType,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<EventResponseDto> { Data = result.Value });
    }

    /// <summary>
    /// Fires a sample event of this type through the channel's response and its pipeline, with the caller as the
    /// acting user and the viewers and other fields from the sample tables, and reports what was presented: the chat
    /// line, the speech, the overlay alerts and the pipeline steps. A live test behaves like the real event: every
    /// step of the response runs. It publishes no event and writes no activity or journal row.
    /// Warns (codes) when the response is disabled, has no pipeline, or no overlay browser source is attached.
    /// Without <c>live=true</c> it is a preview: what would be sent and run, with nothing sent anywhere.
    /// </summary>
    [RequireAction("eventresponses:write")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [HttpPost("{eventType}/test")]
    [ProducesResponseType<StatusResponseDto<EventResponseTestResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TestEventResponse(
        string channelId,
        string eventType,
        CancellationToken ct,
        [FromQuery] bool live = false
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return ResultResponse(Errors.ChannelNotFound<EventResponseTestResult>(channelId));
        if (!Guid.TryParse(_currentUser.UserId, out Guid callerId))
            return UnauthenticatedResponse();

        Result<EventResponseTestResult> result = live switch
        {
            true => await _eventResponseTest.FireAsync(broadcasterId, eventType, callerId, ct),
            false => await _eventResponseTest.PreviewAsync(broadcasterId, eventType, callerId, ct),
        };
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<EventResponseTestResult> { Data = result.Value });
    }

    /// <summary>
    /// Reset the configured response for an event type back to its seeded default (the platform default line,
    /// or the supplied pipeline of a cheer or raid event). The row is a fixed catalogue entry keyed by event type — this never deletes it.
    /// A row bound to a pipeline, command or action is refused (400 <c>CONFIRMATION_REQUIRED</c>, naming the
    /// binding that would be lost) unless the request carries <c>confirm=true</c>.
    /// </summary>
    [StreamerSettings]
    [RequireAction("eventresponses:write")]
    [NotDestructive(
        "Resets one EventResponse row to its seeded default (the platform line or the supplied pipeline) - the row itself is never removed; EventResponse REFERENCES a pipeline (PipelineId) but no entity carries an EventResponseId FK, so the pipeline it pointed at is untouched."
    )]
    [HttpPost("{eventType}/reset")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ResetEventResponse(
        string channelId,
        string eventType,
        CancellationToken ct,
        [FromQuery] bool confirm = false
    )
    {
        Result result = await _eventResponseService.ResetToDefaultAsync(
            channelId,
            eventType,
            confirm,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }
}
