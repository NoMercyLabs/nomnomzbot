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
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Authorization;
using NomNomzBot.Application.DTOs.Economy;
using NomNomzBot.Application.Economy.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Mini-games + fun-money gambling, and the 18+ consent surface (economy.md §5). Game config is
/// management-floored; playing is community (the optional 18+ gate runs in the service only when the streamer
/// enabled it). A play binds the player + role level from the caller; granting consent binds the subject to the
/// caller (you confirm your own age) — never the body.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/economy/games")]
[Authorize]
[Tags("Economy — Games")]
[StreamerSettings]
public class GamesController(
    IGameService games,
    IAgeConsentService ageConsent,
    IRoleResolver roles,
    IActionAuthorizationService authorization,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>The Gate-2 action a caller must hold to read other viewers' plays.</summary>
    public const string ReadOthersHistoryAction = "economy:ledger:read";

    /// <summary>List the channel's mini-game configurations.</summary>
    [HttpGet]
    [RequireAction("economy:games:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<GameConfigDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListGames(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await games.ListGamesAsync(broadcasterId, ct));
    }

    /// <summary>Create or update a mini-game configuration for the channel.</summary>
    [HttpPut]
    [RequireAction("economy:games:write")]
    public async Task<IActionResult> UpsertGame(
        string channelId,
        [FromBody] UpsertGameConfigRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await games.UpsertGameAsync(broadcasterId, request, ct));
    }

    /// <summary>
    /// Puts one built-in game's settings back on the platform defaults and keeps whether it is on or off. 404 when
    /// the channel has no such game or it has no platform default.
    /// </summary>
    [HttpPost("{gameType}/reset")]
    [RequireAction("economy:games:write")]
    public async Task<IActionResult> ResetGame(
        string channelId,
        string gameType,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await games.ResetGameAsync(broadcasterId, gameType, ct));
    }

    /// <summary>Play a configured game as the authenticated caller, with the player's role level resolved server-side.</summary>
    [HttpPost("{gameConfigId:guid}/play")]
    [RequireAction("economy:games:play")]
    public async Task<IActionResult> Play(
        string channelId,
        Guid gameConfigId,
        [FromBody] PlayGameRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        Result<int> level = await roles.ResolveEffectiveLevelAsync(caller, broadcasterId, ct);
        if (level.IsFailure)
            return ResultResponse(level);
        PlayGameRequest bound = request with
        {
            GameConfigId = gameConfigId,
            PlayerUserId = caller,
            RoleLevel = level.Value,
        };
        return ResultResponse(await games.PlayAsync(broadcasterId, bound, ct));
    }

    /// <summary>
    /// Page through game-play history (self-or-Gate-2). A caller holding <see cref="ReadOthersHistoryAction"/>
    /// reads the whole channel or any player; everyone else reads only their own plays.
    /// </summary>
    [HttpGet("history")]
    [RequireAction("economy:games:history:read")]
    [ProducesResponseType<PaginatedResponse<GamePlayDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetHistory(
        string channelId,
        [FromQuery] GameHistoryFilter filter,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        GameHistoryFilter scoped = filter;
        if (
            filter.PlayerUserId != caller
            && !await CanReadOthersHistoryAsync(caller, broadcasterId, ct)
        )
        {
            if (filter.PlayerUserId is not null)
                return UnauthorizedResponse();
            scoped = filter with { PlayerUserId = caller };
        }
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<GamePlayDto>> result = await games.GetGameHistoryAsync(
            broadcasterId,
            scoped,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Check whether a viewer has granted 18+ consent on this channel.</summary>
    [HttpGet("consent/{viewerUserId:guid}")]
    [RequireAction("economy:consent:read")]
    [ProducesResponseType<StatusResponseDto<bool>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConsent(
        string channelId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await ageConsent.HasGrantedAsync(broadcasterId, viewerUserId, ct));
    }

    /// <summary>Grant 18+ consent for the authenticated caller — the subject is always the caller confirming their own age.</summary>
    [HttpPost("consent")]
    [RequireAction("economy:consent:write")]
    public async Task<IActionResult> GrantConsent(
        string channelId,
        [FromBody] GrantAgeConsentRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        // You confirm your OWN age — the subject is always the caller.
        GrantAgeConsentRequest bound = request with
        {
            ViewerUserId = caller,
        };
        return ResultResponse(await ageConsent.GrantAsync(broadcasterId, bound, ct));
    }

    /// <summary>Revoke a viewer's 18+ consent on this channel.</summary>
    [NotDestructive(
        "Deletes one ViewerAgeConsent row; no entity carries a ViewerAgeConsentId FK and consent can be re-granted."
    )]
    [HttpDelete("consent/{viewerUserId:guid}")]
    [RequireAction("economy:consent:revoke")]
    public async Task<IActionResult> RevokeConsent(
        string channelId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await ageConsent.RevokeAsync(broadcasterId, viewerUserId, ct));
    }

    private async Task<bool> CanReadOthersHistoryAsync(
        Guid caller,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<bool> authorized = await authorization.AuthorizeActionAsync(
            caller,
            broadcasterId,
            ReadOthersHistoryAction,
            ct
        );
        return authorized is { IsSuccess: true, Value: true };
    }

    private bool TryGetCaller(out Guid caller) => Guid.TryParse(currentUser.UserId, out caller);
}
