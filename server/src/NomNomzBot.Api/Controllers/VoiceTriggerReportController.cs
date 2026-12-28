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
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Platform;

namespace NomNomzBot.Api.Controllers;

/// <summary>
/// The voice-listener page's report call (voice-triggers feature). The listener is conceptually "just
/// another overlay client" for auth purposes: it authenticates with the SAME <c>X-Overlay-Token</c> header
/// mechanism as <see cref="OverlayTicketController"/>, resolved via
/// <see cref="IWidgetService.ResolveBroadcasterIdByOverlayTokenAsync"/> — no new auth scheme. Unlike the
/// SignalR-bound ticket exchange, a plain POST needs no short-lived ticket hop: the long-lived token rides
/// directly in the header on every report (a header, never a query string or WS URL).
/// </summary>
[ApiController]
[Route("overlay/voice-trigger")]
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
[EnableRateLimiting(RateLimitPolicyNames.Anonymous)]
public sealed class VoiceTriggerReportController : ControllerBase
{
    private const string TokenHeaderName = "X-Overlay-Token";

    private readonly IWidgetService _widgetService;
    private readonly IVoiceTriggerService _triggers;
    private readonly IVoiceListenerPresence _presence;
    private readonly IApplicationDbContext _db;

    public VoiceTriggerReportController(
        IWidgetService widgetService,
        IVoiceTriggerService triggers,
        IVoiceListenerPresence presence,
        IApplicationDbContext db
    )
    {
        _db = db;
        _widgetService = widgetService;
        _triggers = triggers;
        _presence = presence;
    }

    /// <summary>The listener tab is open and has the microphone, also while nobody speaks.</summary>
    [HttpPost("alive")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> ReportAlive(CancellationToken ct)
    {
        string token = Request.Headers[TokenHeaderName].ToString();
        if (string.IsNullOrWhiteSpace(token))
            return Unauthorized();

        Guid? broadcasterId = await _widgetService.ResolveBroadcasterIdByOverlayTokenAsync(
            token,
            ct
        );
        if (broadcasterId is null)
            return Unauthorized();

        // The voice trigger page always shows the main channel, also for the tab of a linked channel.
        _presence.Seen(await ConfigOwner.ResolveAsync(_db, broadcasterId.Value, ct));
        return NoContent();
    }

    /// <summary>Report a heard transcript; the server decides which (if any) trigger fired.</summary>
    [HttpPost("report")]
    [ProducesResponseType<VoiceTriggerReportResultDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Report(
        [FromBody] ReportVoiceTriggerRequest request,
        CancellationToken ct
    )
    {
        string? token = Request.Headers[TokenHeaderName].ToString();
        if (string.IsNullOrWhiteSpace(token))
            return Unauthorized();

        Guid? broadcasterId = await _widgetService.ResolveBroadcasterIdByOverlayTokenAsync(
            token,
            ct
        );
        if (broadcasterId is null)
            return Unauthorized();

        Result<VoiceTriggerReportResultDto> result = await _triggers.ReportAsync(
            broadcasterId.Value,
            request.Transcript,
            ct
        );
        if (result.IsFailure)
            return BadRequest(new { result.ErrorMessage });

        return Ok(result.Value);
    }
}
