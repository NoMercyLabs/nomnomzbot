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
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The channel search behind each admin page that acts on one channel. Every page has its own route, gated on
/// the key that page already needs, so an operator without <c>tenant:read</c> still finds a suspended channel.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/channel-choices")]
[PlatformPlane]
[Authorize]
[Tags("Admin")]
[EnableRateLimiting(RateLimitPolicyNames.Read)]
public class AdminChannelChoicesController(IChannelService channels) : BaseController
{
    /// <summary>Finds a channel by name for the billing page.</summary>
    [HttpGet("billing")]
    [Authorize(Policy = IamPermissionKeys.BillingRead)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChannelChoiceDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ForBilling([FromQuery] string? search, CancellationToken ct) =>
        ResultResponse(await channels.SearchChannelChoicesAsync(search, ct));

    /// <summary>Finds a channel by name for the event replay page.</summary>
    [HttpGet("event-replay")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChannelChoiceDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ForEventReplay(
        [FromQuery] string? search,
        CancellationToken ct
    ) => ResultResponse(await channels.SearchChannelChoicesAsync(search, ct));

    /// <summary>Finds a channel by name for the feature flag overrides.</summary>
    [HttpGet("feature-flags")]
    [Authorize(Policy = IamPermissionKeys.FeatureFlagWrite)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChannelChoiceDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ForFeatureFlags(
        [FromQuery] string? search,
        CancellationToken ct
    ) => ResultResponse(await channels.SearchChannelChoicesAsync(search, ct));

    /// <summary>Finds a channel by name for the filters of the audit log.</summary>
    [HttpGet("audit-log")]
    [Authorize(Policy = IamPermissionKeys.AuditRead)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChannelChoiceDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ForAuditLog(
        [FromQuery] string? search,
        CancellationToken ct
    ) => ResultResponse(await channels.SearchChannelChoicesAsync(search, ct));
}
