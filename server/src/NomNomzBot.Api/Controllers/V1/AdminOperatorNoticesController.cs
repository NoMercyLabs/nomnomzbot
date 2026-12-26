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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Identity.Dtos;
using NomNomzBot.Application.Identity.Services;
using NomNomzBot.Domain.Identity;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The plain text notices a platform operator sends to the dashboard of one channel. They never go to chat.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/channels/{broadcasterId:guid}/notices")]
[PlatformPlane]
[Authorize]
[Tags("Admin")]
[EnableRateLimiting(RateLimitPolicyNames.Admin)]
public class AdminOperatorNoticesController(
    IOperatorNoticeService notices,
    ICurrentUserService currentUser,
    IIamCallerPrincipalResolverService actingPrincipalResolver
) : BaseController
{
    /// <summary>The notices sent to this channel, newest first, each with the moment it was read.</summary>
    [HttpGet]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.TenantRead)]
    [ProducesResponseType<PaginatedResponse<OperatorNoticeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListNotices(
        Guid broadcasterId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting.WithValue<PagedList<OperatorNoticeDto>>(null!));

        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<OperatorNoticeDto>> result = await notices.ListAsync(
            acting.Value,
            broadcasterId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Sends a plain text notice (at most 500 characters) to the dashboard of this channel.</summary>
    [HttpPost]
    [Authorize(Policy = IamPermissionKeys.TenantNotice)]
    [ProducesResponseType<StatusResponseDto<OperatorNoticeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SendNotice(
        Guid broadcasterId,
        [FromBody] SendOperatorNoticeRequest request,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting.WithValue<OperatorNoticeDto>(null!));
        return ResultResponse(
            await notices.SendAsync(acting.Value, broadcasterId, request.Text, ct)
        );
    }

    /// <summary>Takes back a notice that nobody read yet.</summary>
    [NotDestructive(
        "Soft-deletes one unread notice; its text stays in the audit log and the operator can send it again."
    )]
    [HttpDelete("{noticeId:guid}")]
    [Authorize(Policy = IamPermissionKeys.TenantNotice)]
    public async Task<IActionResult> TakeBackNotice(
        Guid broadcasterId,
        Guid noticeId,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting);
        return ResultResponse(
            await notices.TakeBackAsync(acting.Value, broadcasterId, noticeId, ct)
        );
    }

    private Task<Result<Guid>> ActingPrincipalIdAsync(CancellationToken ct) =>
        actingPrincipalResolver.ResolveActingPrincipalIdAsync(currentUser.UserId, ct);
}
