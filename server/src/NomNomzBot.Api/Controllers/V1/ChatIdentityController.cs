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
using Microsoft.EntityFrameworkCore;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.Chat.Dtos;
using NomNomzBot.Application.Chat.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Twitch.WebApi;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The channel owner's own look in Twitch chat: name color and worn badges. Only the owner may read or
/// change it, because the call acts on the owner's Twitch account, not on the channel.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/chat-identity")]
[Authorize]
[Tags("Chat")]
public class ChatIdentityController : BaseController
{
    private readonly IChatIdentityService _service;
    private readonly IApplicationDbContext _db;
    private readonly ICurrentUserService _currentUser;
    private readonly IViewAsScope _viewAs;
    private readonly ITwitchWebAccessService _webAccess;
    private readonly ITwitchBadgeChoiceService _badgeChoice;

    public ChatIdentityController(
        IChatIdentityService service,
        IApplicationDbContext db,
        ICurrentUserService currentUser,
        IViewAsScope viewAs,
        ITwitchWebAccessService webAccess,
        ITwitchBadgeChoiceService badgeChoice
    )
    {
        _service = service;
        _db = db;
        _currentUser = currentUser;
        _viewAs = viewAs;
        _webAccess = webAccess;
        _badgeChoice = badgeChoice;
    }

    /// <summary>The owner's chat color, the named colors, and the badges on their latest chat line.</summary>
    [HttpGet]
    [RequireAction("chat:read")]
    [ProducesResponseType<StatusResponseDto<ChatIdentityDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(string channelId, CancellationToken ct)
    {
        if (!Guid.TryParse(channelId, out Guid id))
            return BadRequestResponse("Invalid channel id.");

        if (!await IsOwnerAsync(id, ct))
            return UnauthorizedResponse("Only the channel owner can see their chat identity.");

        return ResultResponse(await _service.GetAsync(id, ct));
    }

    /// <summary>Set the owner's chat color: a named color, or a hex value for Turbo and Prime users.</summary>
    [HttpPut("color")]
    [RequireAction("chat:read")]
    [ProducesResponseType<StatusResponseDto<ChatIdentityDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetColor(
        string channelId,
        [FromBody] UpdateChatColorDto request,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid id))
            return BadRequestResponse("Invalid channel id.");

        if (!await IsOwnerAsync(id, ct))
            return UnauthorizedResponse("Only the channel owner can change their chat color.");

        return ResultResponse(await _service.SetColorAsync(id, request.Color, ct));
    }

    /// <summary>
    /// Whether the owner saved a Twitch web session token, and the health of each chat extra built on
    /// Twitch's web API. Never returns the token.
    /// </summary>
    [HttpGet("web-access")]
    [RequireAction("chat:read")]
    [ProducesResponseType<StatusResponseDto<TwitchWebAccessDto>>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetWebAccess(string channelId, CancellationToken ct) =>
        AsOwnerAsync(channelId, (id, _) => _webAccess.GetAsync(id, ct), ct);

    /// <summary>Save the owner's Twitch web session token (write-only) and check each chat extra once.</summary>
    [HttpPut("web-access")]
    [RequireAction("chat:read")]
    [ProducesResponseType<StatusResponseDto<TwitchWebAccessDto>>(StatusCodes.Status200OK)]
    public Task<IActionResult> SaveWebAccess(
        string channelId,
        [FromBody] SaveTwitchWebTokenDto request,
        CancellationToken ct
    ) =>
        AsOwnerAsync(
            channelId,
            (id, ownerId) => _webAccess.SaveTokenAsync(id, ownerId, request.Token, ct),
            ct
        );

    /// <summary>Remove the owner's Twitch web session token and every chat extra state.</summary>
    [NotDestructive(
        "Revokes the owner's own twitch_web vault connection and drops its capability health rows; nothing else references them, and saving a token again restores the feature."
    )]
    [HttpDelete("web-access")]
    [RequireAction("chat:read")]
    [ProducesResponseType<StatusResponseDto<TwitchWebAccessDto>>(StatusCodes.Status200OK)]
    public Task<IActionResult> RemoveWebAccess(string channelId, CancellationToken ct) =>
        AsOwnerAsync(channelId, (id, _) => _webAccess.RemoveTokenAsync(id, ct), ct);

    /// <summary>The badges the owner may wear in this chat and the one worn now (Twitch's web API).</summary>
    [HttpGet("badge-choice")]
    [RequireAction("chat:read")]
    [ProducesResponseType<StatusResponseDto<TwitchBadgeChoiceDto>>(StatusCodes.Status200OK)]
    public Task<IActionResult> GetBadgeChoice(string channelId, CancellationToken ct) =>
        AsOwnerAsync(channelId, (id, _) => _badgeChoice.GetAsync(id, ct), ct);

    /// <summary>Wear one badge in this chat (Twitch's web API).</summary>
    [HttpPut("badge-choice")]
    [RequireAction("chat:read")]
    [ProducesResponseType<StatusResponseDto<TwitchBadgeChoiceDto>>(StatusCodes.Status200OK)]
    public Task<IActionResult> SelectBadge(
        string channelId,
        [FromBody] SelectTwitchBadgeDto request,
        CancellationToken ct
    ) => AsOwnerAsync(channelId, (id, _) => _badgeChoice.SelectAsync(id, request, ct), ct);

    /// <summary>Runs <paramref name="action"/> with the channel id and the owner's user id, owner only.</summary>
    private async Task<IActionResult> AsOwnerAsync<T>(
        string channelId,
        Func<Guid, Guid, Task<Result<T>>> action,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid id))
            return BadRequestResponse("Invalid channel id.");

        if (!await IsOwnerAsync(id, ct) || !Guid.TryParse(_currentUser.UserId, out Guid ownerId))
            return UnauthorizedResponse("Only the channel owner can use their Twitch web access.");

        return ResultResponse(await action(id, ownerId));
    }

    private async Task<bool> IsOwnerAsync(Guid channelId, CancellationToken ct)
    {
        // Viewing as a lower role, the owner is not the owner for this write.
        if (
            _viewAs.CeilingLevel is not null
            || !Guid.TryParse(_currentUser.UserId, out Guid userId)
        )
            return false;

        return await _db.Channels.AnyAsync(c => c.Id == channelId && c.OwnerUserId == userId, ct);
    }
}
