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
/// Currency configuration, wallets, the ledger, and transfers (economy.md §5). Gate 1 = <c>[Authorize]</c> +
/// tenant resolution (channel access); Gate 2 = the per-route <c>[RequireAction]</c> floor.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/economy")]
[Authorize]
[Tags("Economy — Currency")]
[StreamerSettings]
public class CurrencyController(
    ICurrencyConfigService config,
    ICurrencyAccountService accounts,
    IActionAuthorizationService authorization,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>The Gate-2 action a caller must hold to send from a wallet that is not their own.</summary>
    public const string MoveOthersMoneyAction = "economy:account:adjust";

    public record FreezeBody(bool Frozen);

    /// <summary>Read the channel's currency configuration.</summary>
    [HttpGet("config")]
    [RequireAction("economy:config:read")]
    [ProducesResponseType<StatusResponseDto<CurrencyConfigDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetConfig(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await config.GetConfigAsync(broadcasterId, ct));
    }

    /// <summary>Create or replace the channel's currency configuration.</summary>
    [HttpPut("config")]
    [RequireAction("economy:config:write")]
    public async Task<IActionResult> UpsertConfig(
        string channelId,
        [FromBody] UpsertCurrencyConfigRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await config.UpsertConfigAsync(broadcasterId, request, ct));
    }

    /// <summary>List the channel's currency earning rules.</summary>
    [HttpGet("earning-rules")]
    [RequireAction("economy:earning-rules:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<EarningRuleDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListEarningRules(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await config.ListEarningRulesAsync(broadcasterId, ct));
    }

    /// <summary>Create or update an earning rule for the channel.</summary>
    [HttpPut("earning-rules")]
    [RequireAction("economy:earning-rules:write")]
    public async Task<IActionResult> UpsertEarningRule(
        string channelId,
        [FromBody] UpsertEarningRuleRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await config.UpsertEarningRuleAsync(broadcasterId, request, ct));
    }

    /// <summary>Delete an earning rule from the channel.</summary>
    [NotDestructive(
        "Deletes one earning-rule row; no entity carries an earning-rule FK (ledger entries record the amount, not the rule id)."
    )]
    [HttpDelete("earning-rules/{ruleId:guid}")]
    [RequireAction("economy:earning-rules:delete")]
    public async Task<IActionResult> DeleteEarningRule(
        string channelId,
        Guid ruleId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(await config.DeleteEarningRuleAsync(broadcasterId, ruleId, ct));
    }

    /// <summary>List the channel's currency accounts (wallets), paginated.</summary>
    [HttpGet("accounts")]
    [RequireAction("economy:accounts:read")]
    [ProducesResponseType<PaginatedResponse<CurrencyAccountDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListAccounts(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<CurrencyAccountDto>> result = await accounts.ListAccountsAsync(
            broadcasterId,
            pagination,
            request.Search,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>
    /// The caller's OWN wallet on this channel — the <c>self</c> arm of economy.md §5's
    /// <c>economy:account:read</c> "self-or-Gate-2". It binds the subject to the authenticated caller and can
    /// only ever return that caller's account, so it carries no Gate-2 floor (community / Everyone): a
    /// participant reads their own balance here without the Moderator <c>economy:account:read</c> the keyed
    /// <c>accounts/{viewerUserId}</c> route demands. <c>me</c> is a literal, so it never shadows the guid route.
    /// </summary>
    [HttpGet("accounts/me")]
    [ProducesResponseType<StatusResponseDto<CurrencyAccountDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMyAccount(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        return ResultResponse(await accounts.GetOrCreateAccountAsync(broadcasterId, caller, ct));
    }

    /// <summary>Read a viewer's wallet by user id, creating the account on first access (the Gate-2 arm of self-or-Gate-2).</summary>
    [HttpGet("accounts/{viewerUserId:guid}")]
    [RequireAction("economy:account:read")]
    [ProducesResponseType<StatusResponseDto<CurrencyAccountDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAccount(
        string channelId,
        Guid viewerUserId,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(
            await accounts.GetOrCreateAccountAsync(broadcasterId, viewerUserId, ct)
        );
    }

    /// <summary>Page through a viewer's currency ledger entries.</summary>
    [HttpGet("accounts/{viewerUserId:guid}/ledger")]
    [RequireAction("economy:ledger:read")]
    [ProducesResponseType<PaginatedResponse<CurrencyLedgerEntryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetLedger(
        string channelId,
        Guid viewerUserId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<CurrencyLedgerEntryDto>> result = await accounts.GetLedgerAsync(
            broadcasterId,
            viewerUserId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Admin-adjust a viewer's balance, binding the subject to the route and the actor to the authenticated caller.</summary>
    [HttpPost("accounts/{viewerUserId:guid}/adjust")]
    [RequireAction("economy:account:adjust")]
    public async Task<IActionResult> Adjust(
        string channelId,
        Guid viewerUserId,
        [FromBody] AdminAdjustCommand command,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        // Bind the subject to the route and the actor to the caller — never trust the body for either.
        AdminAdjustCommand bound = command with
        {
            ViewerUserId = viewerUserId,
            ActorUserId = caller,
        };
        return ResultResponse(await accounts.AdminAdjustAsync(broadcasterId, bound, ct));
    }

    /// <summary>Freeze or unfreeze a viewer's wallet.</summary>
    [HttpPost("accounts/{viewerUserId:guid}/freeze")]
    [RequireAction("economy:account:freeze")]
    public async Task<IActionResult> Freeze(
        string channelId,
        Guid viewerUserId,
        [FromBody] FreezeBody body,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(
            await accounts.SetFrozenAsync(broadcasterId, viewerUserId, body.Frozen, ct)
        );
    }

    /// <summary>
    /// Transfer currency between viewers. The actor is always the authenticated caller. The sender is the
    /// caller's own wallet unless the caller holds <see cref="MoveOthersMoneyAction"/>; only then may the body
    /// name another viewer as the source (self-or-Gate-2).
    /// </summary>
    [HttpPost("transfer")]
    [RequireAction("economy:transfer:write")]
    public async Task<IActionResult> Transfer(
        string channelId,
        [FromBody] TransferCommand command,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        if (
            command.FromViewerUserId != caller
            && !await CanMoveOthersMoneyAsync(caller, broadcasterId, ct)
        )
            return UnauthorizedResponse();
        TransferCommand bound = command with { ActorUserId = caller };
        return ResultResponse(await accounts.TransferAsync(broadcasterId, bound, ct));
    }

    private async Task<bool> CanMoveOthersMoneyAsync(
        Guid caller,
        Guid broadcasterId,
        CancellationToken ct
    )
    {
        Result<bool> authorized = await authorization.AuthorizeActionAsync(
            caller,
            broadcasterId,
            MoveOthersMoneyAction,
            ct
        );
        return authorized is { IsSuccess: true, Value: true };
    }

    private bool TryGetCaller(out Guid caller) => Guid.TryParse(currentUser.UserId, out caller);
}
