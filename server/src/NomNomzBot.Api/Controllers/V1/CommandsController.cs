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

using System.Security.Claims;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Custom command CRUD for a channel — the dashboard operator's commands page.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/commands")]
[Authorize]
[Tags("Commands")]
[StreamerSettings]
public class CommandsController : BaseController
{
    private readonly ICommandService _commandService;
    private readonly ICommandPresetService _presetService;

    public CommandsController(ICommandService commandService, ICommandPresetService presetService)
    {
        _commandService = commandService;
        _presetService = presetService;
    }

    /// <summary>
    /// The fun-command presets (<c>!8ball</c>, <c>!hug</c>, …) exactly as a reset writes them back, so the
    /// dashboard can show what a reset changes before the streamer confirms it. Its own path, not
    /// <c>commands/presets</c>, so it can never shadow a command the streamer named "presets".
    /// </summary>
    [RequireAction("commands:read")]
    [HttpGet("~/api/v{version:apiVersion}/channels/{channelId}/command-presets")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<CommandPresetDto>>>(
        StatusCodes.Status200OK
    )]
    public IActionResult ListPresets(string channelId) =>
        Ok(
            new StatusResponseDto<IReadOnlyList<CommandPresetDto>>
            {
                Data = _presetService.ListPresets(),
            }
        );

    /// <summary>
    /// Reset a seeded fun command back to its preset. Keeps the command's name and on/off state; everything
    /// else (responses, description, permission, cooldowns, aliases, matching) goes back to the preset.
    /// </summary>
    [NotDestructive(
        "Overwrites one Command row's own settings with its preset; the row, its id and every reference to it stay."
    )]
    [RequireAction("commands:write")]
    [HttpPost("{commandName}/reset-to-preset")]
    [ProducesResponseType<StatusResponseDto<CommandDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ResetToPreset(
        string channelId,
        string commandName,
        CancellationToken ct
    )
    {
        Result<CommandDto> result = await _presetService.ResetAsync(channelId, commandName, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<CommandDto> { Data = result.Value });
    }

    /// <summary>List the channel's custom commands, paginated, for the dashboard's commands page.</summary>
    [RequireAction("commands:read")]
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<CommandListItem>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListCommands(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<CommandListItem>> result = await _commandService.ListAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Get a single custom command by name.</summary>
    [RequireAction("commands:read")]
    [HttpGet("{commandName}")]
    [ProducesResponseType<StatusResponseDto<CommandDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCommand(
        string channelId,
        string commandName,
        CancellationToken ct
    )
    {
        Result<CommandDto> result = await _commandService.GetAsync(channelId, commandName, ct);
        return ResultResponse(result);
    }

    /// <summary>Create a new custom command for the channel.</summary>
    [RequireAction("commands:write")]
    [HttpPost]
    [ProducesResponseType<StatusResponseDto<CommandDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateCommand(
        string channelId,
        [FromBody] CreateCommandDto request,
        CancellationToken ct
    )
    {
        Result<CommandDto> result = await _commandService.CreateAsync(channelId, request, ct);
        if (result.IsFailure)
            return ResultResponse(result);

        return CreatedAtAction(
            nameof(GetCommand),
            new { channelId, commandName = result.Value.Name },
            new StatusResponseDto<CommandDto>
            {
                Data = result.Value,
                Message = "Command created successfully.",
            }
        );
    }

    /// <summary>Update an existing custom command.</summary>
    [RequireAction("commands:write")]
    [HttpPut("{commandName}")]
    [ProducesResponseType<StatusResponseDto<CommandDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateCommand(
        string channelId,
        string commandName,
        [FromBody] UpdateCommandDto request,
        CancellationToken ct
    )
    {
        Result<CommandDto> result = await _commandService.UpdateAsync(
            channelId,
            commandName,
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<CommandDto> { Data = result.Value });
    }

    /// <summary>
    /// Everything that still runs the command, counted per surface. A delete is refused while any of it is bound;
    /// the dashboard reads this first so the confirm names what to move or remove.
    /// </summary>
    [RequireAction("commands:write")]
    [HttpGet("{commandName}/blast-radius")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCommandDeleteBlastRadius(
        string channelId,
        string commandName,
        CancellationToken ct
    )
    {
        Result<BlastRadiusDto> result = await _commandService.GetDeleteBlastRadiusAsync(
            channelId,
            commandName,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<BlastRadiusDto> { Data = result.Value });
    }

    /// <summary>Delete a custom command.</summary>
    [NotDestructive(
        "The delete is refused with 409 COMMAND_IN_USE and the full list of bound rows while any binding surface still runs the command, so nothing a delete could break is left bound."
    )]
    [RequireAction("commands:write")]
    [HttpDelete("{commandName}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteCommand(
        string channelId,
        string commandName,
        CancellationToken ct
    )
    {
        string actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        Result result = await _commandService.DeleteAsync(channelId, commandName, actorId, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }
}
