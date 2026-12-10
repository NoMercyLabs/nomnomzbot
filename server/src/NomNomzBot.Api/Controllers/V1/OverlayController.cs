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
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Dashboard.Dtos;
using NomNomzBot.Application.Dashboard.Services;
using NomNomzBot.Application.Music.Dtos;
using NomNomzBot.Application.Music.Services;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The PUBLIC overlay surface (widgets-overlays.md §5b) — the only widget read a browser source hits without a
/// user session. Auth is the per-channel <c>OverlayToken</c> (a query param), never the user JWT. The manifest lists
/// the channel's live widgets + bundle URLs; the bundle endpoint serves a widget's active compiled bundle, which the
/// overlay host page injects.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/overlay")]
[AllowAnonymous]
[Tags("Overlay")]
public class OverlayController : BaseController
{
    /// <summary>The header the overlay SDK sends its token in, so the token stays out of URLs and logs.</summary>
    private const string TokenHeaderName = "X-Overlay-Token";

    private readonly IWidgetService _widgetService;
    private readonly IStreamStatsService _streamStats;

    private readonly ITemplateResolver _templates;

    public OverlayController(
        IWidgetService widgetService,
        IStreamStatsService streamStats,
        ITemplateResolver templates
    )
    {
        _templates = templates;
        _widgetService = widgetService;
        _streamStats = streamStats;
    }

    /// <summary>
    /// The overlay token of the request: the <c>?token=</c> query when present (older clients), else the
    /// <c>X-Overlay-Token</c> header the SDK sends.
    /// </summary>
    private string? ResolveToken(string? queryToken) =>
        string.IsNullOrWhiteSpace(queryToken) switch
        {
            true => Request.Headers[TokenHeaderName].ToString(),
            false => queryToken,
        };

    /// <summary>Resolve a channel's overlay manifest by its overlay token.</summary>
    [HttpGet("manifest")]
    [ProducesResponseType<StatusResponseDto<OverlayManifest>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetManifest([FromQuery] string? token, CancellationToken ct)
    {
        token = ResolveToken(token);
        if (string.IsNullOrWhiteSpace(token))
            return BadRequestResponse("An overlay token is required.");

        Result<OverlayManifest> result = await _widgetService.GetOverlayManifestAsync(token, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<OverlayManifest> { Data = result.Value });
    }

    /// <summary>
    /// A short-lived scoped Spotify access token for the OBS playback widget's in-browser Web Playback SDK
    /// player. Never the refresh token; the widget re-fetches this whenever the SDK's <c>getOAuthToken</c>
    /// callback fires (roughly hourly, matching Spotify's own token lifetime).
    /// </summary>
    [HttpGet("spotify-token")]
    [ProducesResponseType<StatusResponseDto<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSpotifyPlaybackToken(
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        token = ResolveToken(token);
        if (string.IsNullOrWhiteSpace(token))
            return BadRequestResponse("An overlay token is required.");

        Result<string> result = await _widgetService.GetSpotifyPlaybackTokenAsync(token, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<string> { Data = result.Value });
    }

    /// <summary>
    /// The current playback state, so a now-playing widget can render the real track the instant it mounts
    /// instead of showing nothing until the next <c>music.nowPlaying</c> hub event arrives. <c>Data</c> is null
    /// when the music service reports nothing.
    /// </summary>
    [HttpGet("now-playing")]
    [ProducesResponseType<StatusResponseDto<NowPlayingShapeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetNowPlayingSnapshot(
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        token = ResolveToken(token);
        if (string.IsNullOrWhiteSpace(token))
            return BadRequestResponse("An overlay token is required.");

        Result<NowPlayingShapeDto?> result = await _widgetService.GetNowPlayingSnapshotAsync(
            token,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<NowPlayingShapeDto?> { Data = result.Value });
    }

    /// <summary>
    /// A single script-storage value for this channel, so a widget can bootstrap durable game/session state
    /// (e.g. the current holder of a hot-potato reward) the instant it mounts instead of waiting for the next
    /// live event.
    /// </summary>
    [HttpGet("storage/{key}")]
    [ProducesResponseType<StatusResponseDto<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetScriptStorageValue(
        string key,
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        token = ResolveToken(token);
        if (string.IsNullOrWhiteSpace(token))
            return BadRequestResponse("An overlay token is required.");

        Result<string?> result = await _widgetService.GetScriptStorageValueAsync(token, key, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<string?> { Data = result.Value });
    }

    /// <summary>
    /// Renders a template for the token's channel through the one resolver, for the SDK's
    /// <c>template.render</c>. One route for every helper. <paramref name="values"/> is a JSON object of text,
    /// number and boolean values that seed the render. It only reads and speaks nothing.
    /// </summary>
    [HttpGet("template-render")]
    [ProducesResponseType<StatusResponseDto<string>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RenderTemplate(
        [FromQuery] string? template,
        [FromQuery] string? values,
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        token = ResolveToken(token);
        if (string.IsNullOrWhiteSpace(token))
            return BadRequestResponse("An overlay token is required.");

        Result<Dictionary<string, string>> seeds = TemplateRenderInput.Parse(template, values);
        if (seeds.IsFailure)
            return BadRequestResponse(seeds.ErrorMessage!);

        Guid? broadcasterId = await _widgetService.ResolveBroadcasterIdByOverlayTokenAsync(
            token,
            ct
        );
        if (broadcasterId is null)
            return NotFoundResponse("No channel found for the provided overlay token.");

        string text = await _templates.ResolveAsync(template!, seeds.Value, broadcasterId, ct);
        return Ok(new StatusResponseDto<string> { Data = text });
    }

    /// <summary>
    /// Any metrics of one stream of the token's channel (the latest, live or ended, when <paramref name="streamId"/>
    /// is omitted): the same answer as the dashboard's <c>stream-stats</c>, for the SDK's
    /// <c>data.streamStats</c>. <paramref name="metrics"/> is a comma-separated key list; an unknown key is a 400.
    /// </summary>
    [HttpGet("stream-stats")]
    [ProducesResponseType<StatusResponseDto<StreamStatsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStreamStats(
        [FromQuery] string? streamId,
        [FromQuery] string? metrics,
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        token = ResolveToken(token);
        if (string.IsNullOrWhiteSpace(token))
            return BadRequestResponse("An overlay token is required.");

        Guid? broadcasterId = await _widgetService.ResolveBroadcasterIdByOverlayTokenAsync(
            token,
            ct
        );
        if (broadcasterId is null)
            return NotFoundResponse("No channel found for the provided overlay token.");

        string[]? keys = metrics?.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
        return ResultResponse(await _streamStats.GetAsync(broadcasterId.Value, streamId, keys, ct));
    }

    /// <summary>The channel's current playback queue (excluding the now-playing track).</summary>
    [HttpGet("queue")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<MusicQueueItem>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetQueueSnapshot(
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        token = ResolveToken(token);
        if (string.IsNullOrWhiteSpace(token))
            return BadRequestResponse("An overlay token is required.");

        Result<IReadOnlyList<MusicQueueItem>> result = await _widgetService.GetQueueSnapshotAsync(
            token,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<IReadOnlyList<MusicQueueItem>> { Data = result.Value });
    }

    /// <summary>
    /// Serve a widget's active compiled bundle. The URL carries the content hash as <c>?v=</c>, so the response is
    /// safely long-cacheable (a new compile / rollback changes the hash → a fresh URL the host fetches instead).
    /// </summary>
    [HttpGet("bundle/{widgetId}")]
    [Produces("text/html", "application/javascript")]
    public async Task<IActionResult> GetBundle(
        string widgetId,
        [FromQuery] string? token,
        CancellationToken ct
    )
    {
        token = ResolveToken(token);
        if (string.IsNullOrWhiteSpace(token))
            return BadRequestResponse("An overlay token is required.");

        Result<OverlayBundle> result = await _widgetService.GetOverlayBundleAsync(
            token,
            widgetId,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        // A vanilla widget's bundle is browser-ready HTML; a framework widget's is a JS module.
        string contentType = (result.Value.Framework == "vanilla") switch
        {
            true => "text/html; charset=utf-8",
            false => "application/javascript; charset=utf-8",
        };
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        // Tell the overlay host which framework this bundle is: for "vue" it injects the Vue runtime
        // (/overlay/vue.js) into the widget iframe before the bundle, so window.Vue exists when the bundle mounts.
        Response.Headers["X-Widget-Framework"] = result.Value.Framework;
        return Content(result.Value.Content, contentType);
    }
}
