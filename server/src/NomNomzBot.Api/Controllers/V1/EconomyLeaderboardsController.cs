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
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Economy leaderboards (economy.md §5): config CRUD (management), the live ranking (community — Everyone when
/// the config is public), and the viewer opt-out / opt-in toggles.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/economy/leaderboards")]
[Authorize]
[Tags("Economy — Leaderboards")]
[StreamerSettings]
public class EconomyLeaderboardsController(
    IEconomyLeaderboardService leaderboards,
    IActionAuthorizationService authorization,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>The Gate-2 action a caller must hold to opt another viewer in or out.</summary>
    public const string ManageOthersConsentAction = "economy:leaderboards:config:write";

    /// <summary>The Gate-2 action a caller must hold to read a private leaderboard.</summary>
    public const string ReadConfigsAction = "economy:leaderboards:config:read";

    /// <summary>List the channel's leaderboard configurations.</summary>
    [HttpGet("configs")]
    [RequireAction(ReadConfigsAction)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<LeaderboardConfigDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListConfigs(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await leaderboards.ListConfigsAsync(broadcasterId, ct));
    }

    /// <summary>Create or update a leaderboard configuration for the channel.</summary>
    [HttpPut("configs")]
    [RequireAction("economy:leaderboards:config:write")]
    public async Task<IActionResult> UpsertConfig(
        string channelId,
        [FromBody] UpsertLeaderboardConfigRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await leaderboards.UpsertConfigAsync(broadcasterId, request, ct));
    }

    /// <summary>
    /// Real, counted blast radius for deleting this leaderboard configuration (S-CONSEQ). The dashboard MUST call this and render the
    /// result before the confirm can proceed.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("configs/{configId:guid}/blast-radius")]
    [RequireAction("economy:leaderboards:read")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeleteConfigBlastRadius(
        string channelId,
        Guid configId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(
            await leaderboards.GetDeleteConfigBlastRadiusAsync(broadcasterId, configId, ct)
        );
    }

    /// <summary>Delete a leaderboard configuration by id. The confirm step calls
    /// <see cref="GetDeleteConfigBlastRadius"/> first and shows the counted dependents before this runs.</summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("configs/{configId:guid}")]
    [RequireAction("economy:leaderboards:config:delete")]
    public async Task<IActionResult> DeleteConfig(
        string channelId,
        Guid configId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await leaderboards.DeleteConfigAsync(broadcasterId, configId, ct));
    }

    /// <summary>Read the live ranking for a leaderboard, optionally limited to the top N entries.</summary>
    [HttpGet("{configId:guid}")]
    [RequireAction("economy:leaderboards:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<LeaderboardEntryDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetRanking(
        string channelId,
        Guid configId,
        [FromQuery] int? top,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<IReadOnlyList<LeaderboardConfigDto>> configs = await leaderboards.ListConfigsAsync(
            broadcasterId,
            ct
        );
        if (configs.IsFailure)
            return ResultResponse(configs);
        bool isPrivate = configs.Value.Any(c => c.Id == configId && !c.IsPublic);
        if (isPrivate && !await HoldsAsync(broadcasterId, ReadConfigsAction, ct))
            return ResultResponse(Result.Failure("Config not found.", "NOT_FOUND"));

        return ResultResponse(await leaderboards.GetRankingAsync(broadcasterId, configId, top, ct));
    }

    /// <summary>Read the calling user's own leaderboard visibility on the channel (opted in unless they opted out).</summary>
    [HttpGet("consent")]
    [RequireAction("economy:leaderboards:opt-in")]
    [ProducesResponseType<StatusResponseDto<LeaderboardConsentDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConsent(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!Guid.TryParse(currentUser.UserId, out Guid caller))
            return UnauthorizedResponse();
        return ResultResponse(await leaderboards.GetConsentAsync(broadcasterId, caller, ct));
    }

    /// <summary>Opt a viewer out of the channel's leaderboards, hiding them from rankings.</summary>
    [HttpPost("opt-out/{viewerUserId:guid}")]
    [RequireAction("economy:leaderboards:opt-out")]
    public async Task<IActionResult> OptOut(
        string channelId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!await CanToggleAsync(broadcasterId, viewerUserId, ct))
            return UnauthorizedResponse();
        return ResultResponse(await leaderboards.OptOutAsync(broadcasterId, viewerUserId, ct));
    }

    /// <summary>Opt a viewer back into the channel's leaderboards.</summary>
    [HttpPost("opt-in/{viewerUserId:guid}")]
    [RequireAction("economy:leaderboards:opt-in")]
    public async Task<IActionResult> OptIn(
        string channelId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!await CanToggleAsync(broadcasterId, viewerUserId, ct))
            return UnauthorizedResponse();
        return ResultResponse(await leaderboards.OptInAsync(broadcasterId, viewerUserId, ct));
    }

    /// <summary>Self-or-Gate-2: the viewer themselves, or a caller holding <see cref="ManageOthersConsentAction"/>.</summary>
    private async Task<bool> CanToggleAsync(
        Guid broadcasterId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (Guid.TryParse(currentUser.UserId, out Guid caller) && caller == viewerUserId)
            return true;
        return await HoldsAsync(broadcasterId, ManageOthersConsentAction, ct);
    }

    private async Task<bool> HoldsAsync(Guid broadcasterId, string action, CancellationToken ct)
    {
        if (!Guid.TryParse(currentUser.UserId, out Guid caller))
            return false;
        Result<bool> authorized = await authorization.AuthorizeActionAsync(
            caller,
            broadcasterId,
            action,
            ct
        );
        return authorized is { IsSuccess: true, Value: true };
    }
}
