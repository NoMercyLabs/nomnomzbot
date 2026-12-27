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
using NomNomzBot.Application.Contracts.Analytics;
using NomNomzBot.Application.Contracts.Authorization;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Analytics dashboard reads (analytics.md §5). Channel routes are management plane (<c>analytics:read</c>,
/// Moderator floor). Viewer routes are <c>analytics:viewer:read</c> — but a viewer may read their OWN profile/
/// engagement/streak/opt-out without a management role (self-or-Gate-2), so those bind the caller and authorize
/// in-action rather than via the attribute.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId:guid}/analytics")]
[Authorize]
[Tags("Analytics")]
public class AnalyticsController(
    IChannelAnalyticsService channelAnalytics,
    IViewerAnalyticsService viewerAnalytics,
    IYouTubeAnalyticsService youTubeAnalytics,
    IActionAuthorizationService authorization,
    ICurrentUserService currentUser
) : BaseController
{
    // ── Channel (management plane) ───────────────────────────────────────────

    /// <summary>Read the channel's daily analytics series for a date range.</summary>
    [HttpGet("channel/daily")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChannelAnalyticsDailyDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetChannelDaily(
        Guid channelId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct
    ) => ResultResponse(await channelAnalytics.GetDailySeriesAsync(channelId, from, to, ct));

    /// <summary>Read the channel's aggregated analytics summary for a date range.</summary>
    [HttpGet("channel/summary")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<ChannelAnalyticsSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetChannelSummary(
        Guid channelId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct
    ) => ResultResponse(await channelAnalytics.GetSummaryAsync(channelId, from, to, ct));

    /// <summary>Read the channel's activity broken out by streaming platform for a date range (D1).</summary>
    [HttpGet("channel/by-platform")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChannelAnalyticsPlatformSummaryDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetChannelByPlatform(
        Guid channelId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct
    ) => ResultResponse(await channelAnalytics.GetPlatformSummaryAsync(channelId, from, to, ct));

    /// <summary>
    /// Read the channel's own YouTube numbers per day: views, watch time, subscribers gained and lost, and
    /// estimated revenue. Needs the YouTube analytics permission; the revenue is null for a channel that is
    /// not in the YouTube Partner Program.
    /// </summary>
    [HttpGet("youtube/daily")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<YouTubeAnalyticsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetYouTubeDaily(
        Guid channelId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct
    ) => ResultResponse(await youTubeAnalytics.GetDailyAsync(channelId, from, to, ct));

    /// <summary>Read when the channel's chat is busy: weekday x hour message cells for a date range.</summary>
    [HttpGet("channel/chat-hours")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<ChannelChatHoursDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetChannelChatHours(
        Guid channelId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct
    ) => ResultResponse(await channelAnalytics.GetChatHoursAsync(channelId, from, to, ct));

    /// <summary>Count the different people who chatted in each calendar month of a date range.</summary>
    [HttpGet("channel/monthly-chatters")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChannelMonthlyChattersDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetMonthlyChatters(
        Guid channelId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct
    ) => ResultResponse(await channelAnalytics.GetMonthlyChattersAsync(channelId, from, to, ct));

    /// <summary>Rank the channel's commands by successful runs over a date range.</summary>
    [HttpGet("channel/top-commands")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TopCommandDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTopCommands(
        Guid channelId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] int top,
        CancellationToken ct
    ) => ResultResponse(await channelAnalytics.GetTopCommandsAsync(channelId, from, to, top, ct));

    /// <summary>Rank the channel's top viewers by the chosen metric over a date range.</summary>
    [HttpGet("channel/top-viewers")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TopViewerDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTopViewers(
        Guid channelId,
        [FromQuery] TopViewerMetric metric,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        [FromQuery] int top,
        CancellationToken ct
    ) =>
        ResultResponse(
            await channelAnalytics.GetTopViewersAsync(channelId, metric, from, to, top, ct)
        );

    // ── Streams (management plane) — per-stream, not all-time ────────────────

    /// <summary>The channel's stream history, newest first — the per-stream analytics entry point.</summary>
    [HttpGet("streams")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<PaginatedResponse<StreamListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListStreams(
        Guid channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<StreamListItemDto>> result = await channelAnalytics.ListStreamsAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>One stream's per-stream aggregates (messages, chatters, follows, subs, cheers, commands, redemptions, peak viewers).</summary>
    [HttpGet("streams/{streamId}")]
    [RequireAction("analytics:read")]
    [ProducesResponseType<StatusResponseDto<StreamAnalyticsDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStream(
        Guid channelId,
        string streamId,
        CancellationToken ct
    ) => ResultResponse(await channelAnalytics.GetStreamAsync(channelId, streamId, ct));

    // ── Viewers ──────────────────────────────────────────────────────────────

    /// <summary>List viewer analytics profiles matching the query, paginated.</summary>
    [HttpGet("viewers")]
    [RequireAction("analytics:viewer:read")]
    [ProducesResponseType<PaginatedResponse<ViewerProfileListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListViewers(
        Guid channelId,
        [FromQuery] ViewerProfileQuery query,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams paging = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<ViewerProfileListItemDto>> result =
            await viewerAnalytics.ListProfilesAsync(channelId, query, paging, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Read a single viewer's analytics profile (self-or-Gate-2, authorized in-action).</summary>
    [HttpGet("viewers/{viewerUserId:guid}")]
    [ProducesResponseType<StatusResponseDto<ViewerProfileDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetViewer(
        Guid channelId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (!await CanReadViewerAsync(channelId, viewerUserId, ct))
            return UnauthorizedResponse();
        return ResultResponse(await viewerAnalytics.GetProfileAsync(channelId, viewerUserId, ct));
    }

    /// <summary>Read a viewer's engagement series over a date range (self-or-Gate-2).</summary>
    [HttpGet("viewers/{viewerUserId:guid}/engagement")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ViewerEngagementDailyDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetViewerEngagement(
        Guid channelId,
        Guid viewerUserId,
        [FromQuery] DateOnly from,
        [FromQuery] DateOnly to,
        CancellationToken ct
    )
    {
        if (!await CanReadViewerAsync(channelId, viewerUserId, ct))
            return UnauthorizedResponse();
        return ResultResponse(
            await viewerAnalytics.GetEngagementSeriesAsync(channelId, viewerUserId, from, to, ct)
        );
    }

    /// <summary>Read a viewer's current attendance streak (self-or-Gate-2).</summary>
    [HttpGet("viewers/{viewerUserId:guid}/streak")]
    [ProducesResponseType<StatusResponseDto<WatchStreakDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetViewerStreak(
        Guid channelId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (!await CanReadViewerAsync(channelId, viewerUserId, ct))
            return UnauthorizedResponse();
        return ResultResponse(await viewerAnalytics.GetStreakAsync(channelId, viewerUserId, ct));
    }

    /// <summary>Set or clear a viewer's analytics opt-out flag (self-or-Gate-2).</summary>
    [HttpPost("viewers/{viewerUserId:guid}/opt-out")]
    public async Task<IActionResult> SetViewerOptOut(
        Guid channelId,
        Guid viewerUserId,
        [FromBody] SetAnalyticsOptOutRequest request,
        CancellationToken ct
    )
    {
        if (!await CanReadViewerAsync(channelId, viewerUserId, ct))
            return UnauthorizedResponse();
        // The opt-out is the viewer's own choice: a manager may record one, never undo it.
        if (!request.OptedOut && !(TryGetCaller(out Guid caller) && caller == viewerUserId))
            return UnauthorizedResponse("Only the viewer can turn their analytics back on.");
        return ResultResponse(
            await viewerAnalytics.SetAnalyticsOptOutAsync(
                channelId,
                viewerUserId,
                request.OptedOut,
                ct
            )
        );
    }

    /// <summary>Self-or-Gate-2: the viewer themselves, or a caller holding <c>analytics:viewer:read</c>.</summary>
    private async Task<bool> CanReadViewerAsync(
        Guid channelId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (!TryGetCaller(out Guid caller))
            return false;
        if (caller == viewerUserId)
            return true;
        Result<bool> authorized = await authorization.AuthorizeActionAsync(
            caller,
            channelId,
            "analytics:viewer:read",
            ct
        );
        return authorized is { IsSuccess: true, Value: true };
    }

    private bool TryGetCaller(out Guid caller) => Guid.TryParse(currentUser.UserId, out caller);
}
