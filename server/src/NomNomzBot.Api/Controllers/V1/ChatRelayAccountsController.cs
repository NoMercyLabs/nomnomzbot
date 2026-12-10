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
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Marks or unmarks one chatter as a relay account.</summary>
public sealed record SetChatRelayAccountRequest(
    string Provider,
    string UserId,
    string DisplayName,
    bool IsRelay
);

/// <summary>
/// The channel's relay accounts: bots that copy chat from another platform. Their lines show in the chat,
/// marked as relayed, and never count for commands, currency, metrics or first messages.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/chat/relay-accounts")]
[Authorize]
[Tags("Chat")]
public sealed class ChatRelayAccountsController(IChatRelayAccountService relays) : BaseController
{
    /// <summary>List the channel's relay accounts.</summary>
    [RequireAction("moderation:chat:settings:read")]
    [HttpGet]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChatRelayAccountDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> List(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        IReadOnlyList<ChatRelayAccountDto> accounts = await relays.ListAsync(broadcasterId, ct);
        return Ok(new StatusResponseDto<IReadOnlyList<ChatRelayAccountDto>> { Data = accounts });
    }

    /// <summary>Mark or unmark one chatter as a relay account. Returns the new list.</summary>
    [RequireAction("moderation:chat:settings:write")]
    [HttpPut]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ChatRelayAccountDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> Set(
        string channelId,
        [FromBody] SetChatRelayAccountRequest request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");

        Result<IReadOnlyList<ChatRelayAccountDto>> result = await relays.SetAsync(
            broadcasterId,
            new(request.Provider, request.UserId, request.DisplayName),
            request.IsRelay,
            ct
        );
        return ResultResponse(result);
    }
}
