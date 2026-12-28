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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Cross-channel savings jars (economy.md §5). The service's membership predicate is the real cross-tenant
/// guard; the controller binds the jar id from the route, the contributor from the authenticated caller, and a
/// withdrawal's actor from the caller — never from the body.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/economy/jars")]
[Authorize]
[Tags("Economy — Savings Jars")]
[StreamerSettings]
public class SavingsJarsController(ISavingsJarService jars, ICurrentUserService currentUser)
    : BaseController
{
    /// <summary>List the savings jars this channel is a member of.</summary>
    [HttpGet]
    [RequireAction("economy:jars:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<SavingsJarDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListJars(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.ListJarsForChannelAsync(broadcasterId, ct));
    }

    /// <summary>Create a new savings jar owned by this channel.</summary>
    [HttpPost]
    [RequireAction("economy:jars:create")]
    public async Task<IActionResult> CreateJar(
        string channelId,
        [FromBody] CreateSavingsJarRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.CreateJarAsync(broadcasterId, request, ct));
    }

    /// <summary>Read a single savings jar by id, membership permitting.</summary>
    [HttpGet("{jarId:guid}")]
    [RequireAction("economy:jars:read")]
    [ProducesResponseType<StatusResponseDto<SavingsJarDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetJar(string channelId, Guid jarId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.GetJarAsync(broadcasterId, jarId, ct));
    }

    /// <summary>Owner-only partial update of the jar's own fields.</summary>
    [HttpPatch("{jarId:guid}")]
    [RequireAction("economy:jars:update")]
    public async Task<IActionResult> UpdateJar(
        string channelId,
        Guid jarId,
        [FromBody] UpdateSavingsJarRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.UpdateJarAsync(broadcasterId, jarId, request, ct));
    }

    /// <summary>
    /// Real, counted blast radius for deleting this jar (S-CONSEQ). The dashboard MUST call this and render the
    /// result before the confirm can proceed.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("{jarId:guid}/blast-radius")]
    [RequireAction("economy:jars:read")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeleteJarBlastRadius(
        string channelId,
        Guid jarId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.GetDeleteJarBlastRadiusAsync(broadcasterId, jarId, ct));
    }

    /// <summary>Owner-only permanent delete of the jar. The confirm step calls
    /// <see cref="GetDeleteJarBlastRadius"/> first and shows the counted dependents before this runs.</summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{jarId:guid}")]
    [RequireAction("economy:jars:delete")]
    public async Task<IActionResult> DeleteJar(string channelId, Guid jarId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.DeleteJarAsync(broadcasterId, jarId, ct));
    }

    /// <summary>Invite another channel into the jar, binding the jar id from the route.</summary>
    [HttpPost("{jarId:guid}/invite")]
    [RequireAction("economy:jars:invite")]
    public async Task<IActionResult> Invite(
        string channelId,
        Guid jarId,
        [FromBody] InviteChannelRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        InviteChannelRequest bound = request with { JarId = jarId };
        return ResultResponse(await jars.InviteChannelAsync(broadcasterId, bound, ct));
    }

    /// <summary>The jar invites this channel has not accepted yet.</summary>
    [HttpGet("invites")]
    [RequireAction("economy:jars:membership:accept")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<PendingJarInviteDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListPendingInvites(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.ListPendingInvitesAsync(broadcasterId, ct));
    }

    /// <summary>Accept a pending jar membership invitation for this channel.</summary>
    [HttpPost("memberships/{membershipId:guid}/accept")]
    [RequireAction("economy:jars:membership:accept")]
    public async Task<IActionResult> AcceptMembership(
        string channelId,
        Guid membershipId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.AcceptMembershipAsync(broadcasterId, membershipId, ct));
    }

    /// <summary>Revoke a jar membership, removing the channel from the jar.</summary>
    [NotDestructive(
        "Deletes one jar membership row; no entity carries a membership FK (contributions record the jar and the user)."
    )]
    [HttpDelete("memberships/{membershipId:guid}")]
    [RequireAction("economy:jars:membership:revoke")]
    public async Task<IActionResult> RevokeMembership(
        string channelId,
        Guid membershipId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await jars.RevokeMembershipAsync(broadcasterId, membershipId, ct));
    }

    /// <summary>Contribute currency into the jar, binding the contributor to the authenticated caller.</summary>
    [HttpPost("{jarId:guid}/contribute")]
    [RequireAction("economy:jars:contribute")]
    public async Task<IActionResult> Contribute(
        string channelId,
        Guid jarId,
        [FromBody] JarContributeRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        JarContributeRequest bound = request with { JarId = jarId, ContributorUserId = caller };
        return ResultResponse(await jars.ContributeAsync(broadcasterId, bound, ct));
    }

    /// <summary>Withdraw currency from the jar, binding the acting withdrawer to the authenticated caller.</summary>
    [HttpPost("{jarId:guid}/withdraw")]
    [RequireAction("economy:jars:withdraw")]
    public async Task<IActionResult> Withdraw(
        string channelId,
        Guid jarId,
        [FromBody] JarWithdrawRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        JarWithdrawRequest bound = request with { JarId = jarId, ActorUserId = caller };
        return ResultResponse(await jars.WithdrawAsync(broadcasterId, bound, ct));
    }

    /// <summary>Page through the jar's contribution and withdrawal movement history.</summary>
    [HttpGet("{jarId:guid}/history")]
    [RequireAction("economy:jars:history:read")]
    [ProducesResponseType<PaginatedResponse<JarMovementDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(
        string channelId,
        Guid jarId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<JarMovementDto>> result = await jars.GetJarHistoryAsync(
            broadcasterId,
            jarId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    private bool TryGetCaller(out Guid caller) => Guid.TryParse(currentUser.UserId, out caller);
}
