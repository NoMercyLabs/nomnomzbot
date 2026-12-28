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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.Moderation.Dtos;
using NomNomzBot.Application.Moderation.Services;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Moderation.Events;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The platform-wide trust &amp; safety desk (S-ADMIN-8a): correlate one actor's spam-defence detections
/// across EVERY tenant of this deployment, and review/confirm/overturn the account actions the
/// spam-defence engine took automatically. Gated on its own key, <c>trust-safety:review</c> — crossing
/// the tenant boundary and reversing the platform's own automatic calls are what make this privileged.
/// Sibling of <see cref="AdminSpamDefenseController"/> (the platform-defaults editor) and
/// <see cref="AdminSupportController"/> (the read-only per-person desk); a justification is mandatory on
/// every action and lands on the IAM audit row naming the acting operator.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/trust-safety")]
[PlatformPlane]
[Authorize]
[Tags("Admin")]
[EnableRateLimiting(RateLimitPolicyNames.Admin)]
public class AdminTrustSafetyController(
    ITrustSafetyReviewService trustSafety,
    INetworkBlockService networkBlocks,
    ICurrentUserService currentUser,
    IIamCallerPrincipalResolverService actingPrincipalResolver,
    IEventBus eventBus
) : BaseController
{
    /// <summary>
    /// Every actor whose spam-defence detections were recorded in two or more tenants, each with the
    /// real detections that back the correlation.
    /// </summary>
    [HttpGet("cross-tenant-signals")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.TrustSafetyReview)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<CrossTenantAbuseSignalDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetCrossTenantSignals(
        [FromQuery] string justification,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(
                acting.WithValue<IReadOnlyList<CrossTenantAbuseSignalDto>>(null!)
            );
        return ResultResponse(
            await trustSafety.GetCrossTenantSignalsAsync(acting.Value, justification, ct)
        );
    }

    /// <summary>The queue of automatic account actions awaiting review, newest first.</summary>
    [HttpGet("review-queue")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.TrustSafetyReview)]
    [ProducesResponseType<PaginatedResponse<TrustSafetyReviewItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetReviewQueue(
        [FromQuery] string justification,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting.WithValue<PagedList<TrustSafetyReviewItemDto>>(null!));

        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<TrustSafetyReviewItemDto>> result = await trustSafety.GetReviewQueueAsync(
            acting.Value,
            justification,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>The operator agrees with an automatic action: closes the review, the action is untouched.</summary>
    [HttpPost("review-queue/{detectionId:guid}/confirm")]
    [Authorize(Policy = IamPermissionKeys.TrustSafetyReview)]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Confirm(
        Guid detectionId,
        [FromQuery] string justification,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting);
        Result confirmed = await trustSafety.ConfirmAsync(
            acting.Value,
            detectionId,
            justification,
            ct
        );
        await PublishChangeAsync(confirmed, "review", "confirmed", detectionId, ct);
        return ResultResponse(confirmed);
    }

    /// <summary>
    /// The operator disagrees: reverses the real account action before marking the detection overturned.
    /// </summary>
    [HttpPost("review-queue/{detectionId:guid}/overturn")]
    [Authorize(Policy = IamPermissionKeys.TrustSafetyReview)]
    [ProducesResponseType<StatusResponseDto<TrustSafetyOverturnDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Overturn(
        Guid detectionId,
        [FromQuery] string justification,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting);
        Result<TrustSafetyOverturnDto> overturned = await trustSafety.OverturnAsync(
            acting.Value,
            detectionId,
            justification,
            ct
        );
        await PublishChangeAsync(overturned, "review", "overturned", detectionId, ct);
        return ResultResponse(overturned);
    }

    /// <summary>
    /// The real, freshly-computed blast radius a network-wide block against this actor would touch —
    /// the operator must see this BEFORE <see cref="ApplyNetworkBlock"/> will accept a confirmation.
    /// </summary>
    [HttpGet("network-blocks/preview")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.NetworkBlockManage)]
    [ProducesResponseType<StatusResponseDto<NetworkBlockPreviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PreviewNetworkBlock(
        [FromQuery] string targetTwitchUserId,
        [FromQuery] string justification,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting.WithValue<NetworkBlockPreviewDto>(null!));
        return ResultResponse(
            await networkBlocks.PreviewAsync(acting.Value, targetTwitchUserId, justification, ct)
        );
    }

    /// <summary>
    /// Applies a network-wide block: bans the actor on every live tenant channel and installs the
    /// durable deny flag every Gate-2 check reads. Rejects <c>PREVIEW_STALE</c> if the confirmed count no
    /// longer matches a freshly recomputed one.
    /// </summary>
    [HttpPost("network-blocks")]
    [Authorize(Policy = IamPermissionKeys.NetworkBlockManage)]
    [ProducesResponseType<StatusResponseDto<NetworkBlockDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApplyNetworkBlock(
        [FromBody] ApplyNetworkBlockRequest request,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting.WithValue<NetworkBlockDto>(null!));
        Result<NetworkBlockDto> applied = await networkBlocks.ApplyAsync(acting.Value, request, ct);
        if (applied.IsSuccess)
            await PublishChangeAsync(applied, "network-block", "applied", applied.Value.Id, ct);
        return ResultResponse(applied);
    }

    /// <summary>Every network block, newest first — active/partial ones are still enforced.</summary>
    [HttpGet("network-blocks")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.NetworkBlockManage)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<NetworkBlockDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListNetworkBlocks(
        [FromQuery] string justification,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting.WithValue<IReadOnlyList<NetworkBlockDto>>(null!));
        return ResultResponse(await networkBlocks.ListAsync(acting.Value, justification, ct));
    }

    /// <summary>
    /// Lifts a network block: unbans the actor on every tenant the apply actually touched. Stamped fully
    /// lifted only when every leg restores — a partial outcome is returned honestly.
    /// </summary>
    [HttpPost("network-blocks/{blockId:guid}/lift")]
    [Authorize(Policy = IamPermissionKeys.NetworkBlockManage)]
    [ProducesResponseType<StatusResponseDto<NetworkBlockDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> LiftNetworkBlock(
        Guid blockId,
        [FromQuery] string justification,
        CancellationToken ct
    )
    {
        Result<Guid> acting = await ActingPrincipalIdAsync(ct);
        if (acting.IsFailure)
            return ResultResponse(acting.WithValue<NetworkBlockDto>(null!));
        Result<NetworkBlockDto> lifted = await networkBlocks.LiftAsync(
            acting.Value,
            blockId,
            justification,
            ct
        );
        await PublishChangeAsync(lifted, "network-block", "lifted", blockId, ct);
        return ResultResponse(lifted);
    }

    /// <summary>Tells the open operator desks a change landed; a failed action changed nothing, so it says nothing.</summary>
    private async Task PublishChangeAsync(
        Result outcome,
        string area,
        string action,
        Guid subjectId,
        CancellationToken ct
    )
    {
        if (outcome.IsFailure)
            return;

        await eventBus.PublishAsync(
            new TrustSafetyChangedEvent
            {
                BroadcasterId = Guid.Empty,
                Area = area,
                Action = action,
                SubjectId = subjectId,
            },
            ct
        );
    }

    /// <summary>The caller's IAM principal id — a resolve failure DENIES rather than substituting <c>Guid.Empty</c>.</summary>
    private Task<Result<Guid>> ActingPrincipalIdAsync(CancellationToken ct) =>
        actingPrincipalResolver.ResolveActingPrincipalIdAsync(currentUser.UserId, ct);
}
