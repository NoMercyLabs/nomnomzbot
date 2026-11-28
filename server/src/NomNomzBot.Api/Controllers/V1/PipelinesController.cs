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

using System.Text.Json;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Abstractions.Pipeline;
using NomNomzBot.Application.Commands.Dtos;
using NomNomzBot.Application.Commands.Services;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.Contracts.PlatformContent;
using NomNomzBot.Domain.PlatformContent.Entities;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>Manages a channel's pipelines, the action-chain automations behind custom commands and event responses, for the dashboard operator building them in the visual editor.</summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/pipelines")]
[Authorize]
[Tags("Pipelines")]
public class PipelinesController : BaseController
{
    private readonly IPipelineService _pipelineService;
    private readonly IPipelineTestRunService _testRunService;
    private readonly ICommandConfigValidator _validator;
    private readonly IEnumerable<ICommandAction> _actions;
    private readonly IEnumerable<ICommandCondition> _conditions;
    private readonly IPlatformDefaultRestoreService _defaults;
    private readonly IActionPermissionGuard _permissions;
    private readonly ICurrentUserService _currentUser;

    public PipelinesController(
        IPipelineService pipelineService,
        IPipelineTestRunService testRunService,
        ICommandConfigValidator validator,
        IEnumerable<ICommandAction> actions,
        IEnumerable<ICommandCondition> conditions,
        IPlatformDefaultRestoreService defaults,
        IActionPermissionGuard permissions,
        ICurrentUserService currentUser
    )
    {
        _permissions = permissions;
        _currentUser = currentUser;
        _pipelineService = pipelineService;
        _testRunService = testRunService;
        _validator = validator;
        _actions = actions;
        _conditions = conditions;
        _defaults = defaults;
    }

    /// <summary>
    /// What restoring a platform-seeded pipeline (the raid flows) to the platform default would change: its
    /// step count against the default's, or that the step settings go back. 409 NOT_PLATFORM_CONTENT for a
    /// pipeline the channel built itself.
    /// </summary>
    [RequireAction("pipelines:read")]
    [HttpGet("{id:guid}/platform-default")]
    [ProducesResponseType<StatusResponseDto<PlatformDefaultPreviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPlatformDefault(
        string channelId,
        Guid id,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(
            await _defaults.PreviewAsync(broadcasterId, PlatformContentKinds.Pipeline, id, ct)
        );
    }

    /// <summary>Put a platform-seeded pipeline back on the platform default's current version.</summary>
    [RequireAction("pipelines:write")]
    [NotDestructive(
        "Replaces one Pipeline's steps with the platform default through the editor's own save; the pipeline, its id and everything bound to it stay."
    )]
    [HttpPost("{id:guid}/platform-default/restore")]
    [ProducesResponseType<StatusResponseDto<PlatformDefaultPreviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RestorePlatformDefault(
        string channelId,
        Guid id,
        CancellationToken ct
    )
    {
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return BadRequestResponse("Invalid channel id.");
        return ResultResponse(
            await _defaults.RestoreAsync(broadcasterId, PlatformContentKinds.Pipeline, id, ct)
        );
    }

    /// <summary>List the channel's pipelines, paginated.</summary>
    [RequireAction("pipelines:read")]
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<PipelineListItemDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPipelines(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<PipelineListItemDto>> result = await _pipelineService.ListAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Get a single pipeline by id, including its action graph.</summary>
    [RequireAction("pipelines:read")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType<StatusResponseDto<PipelineDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPipeline(string channelId, Guid id, CancellationToken ct)
    {
        Result<PipelineDto> result = await _pipelineService.GetAsync(channelId, id, ct);
        return ResultResponse(result);
    }

    /// <summary>
    /// The action + condition palette the pipeline builder renders from — every registered <see cref="ICommandAction"/>
    /// (grouped by category) and <see cref="ICommandCondition"/>. Sourced from the backend registry so the builder
    /// never drifts out of sync with the ~66 available blocks.
    /// </summary>
    [RequireAction("pipelines:read")]
    [HttpGet("actions")]
    [ProducesResponseType<StatusResponseDto<PipelineCatalogueDto>>(StatusCodes.Status200OK)]
    public IActionResult ListActionCatalogue(string channelId)
    {
        List<PipelineActionDescriptorDto> actions =
        [
            .. _actions
                .Select(a => new PipelineActionDescriptorDto(
                    a.ActionType,
                    a.Category,
                    a.Description,
                    [
                        .. a.Fields.Select(f => new PipelineActionFieldDto(
                            f.Name,
                            f.Kind.ToWireName(),
                            f.Required,
                            f.Repeatable,
                            f.Options,
                            f.Description,
                            f.Templated,
                            f.DeclaresVariable,
                            f.DeclaredVariableDefault,
                            f.MaxItems
                        )),
                    ]
                ))
                .OrderBy(a => a.Category.Key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(a => a.Type, StringComparer.OrdinalIgnoreCase),
        ];
        List<PipelineConditionDescriptorDto> conditions =
        [
            .. _conditions
                .Select(c => new PipelineConditionDescriptorDto(c.ConditionType))
                .OrderBy(c => c.Type, StringComparer.OrdinalIgnoreCase),
        ];
        return Ok(new StatusResponseDto<PipelineCatalogueDto> { Data = new(actions, conditions) });
    }

    /// <summary>Create a new pipeline for the channel.</summary>
    [RequireAction("pipelines:write")]
    [HttpPost]
    [ProducesResponseType<StatusResponseDto<PipelineDto>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreatePipeline(
        string channelId,
        [FromBody] CreatePipelineDto request,
        CancellationToken ct
    )
    {
        Result permitted = await CheckStepPermissionsAsync(channelId, request.GraphJsonCache, ct);
        if (permitted.IsFailure)
            return ResultResponse(permitted);

        Result<PipelineDto> result = await _pipelineService.CreateAsync(channelId, request, ct);
        if (result.IsFailure)
            return ResultResponse(result);

        return CreatedAtAction(
            nameof(GetPipeline),
            new { channelId, id = result.Value.Id },
            new StatusResponseDto<PipelineDto>
            {
                Data = result.Value,
                Message = "Pipeline created successfully.",
            }
        );
    }

    /// <summary>Update an existing pipeline's name, settings, or action graph.</summary>
    [RequireAction("pipelines:write")]
    [HttpPut("{id:guid}")]
    [ProducesResponseType<StatusResponseDto<PipelineDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdatePipeline(
        string channelId,
        Guid id,
        [FromBody] UpdatePipelineDto request,
        CancellationToken ct
    )
    {
        Result permitted = await CheckStepPermissionsAsync(channelId, request.GraphJsonCache, ct);
        if (permitted.IsFailure)
            return ResultResponse(permitted);

        Result<PipelineDto> result = await _pipelineService.UpdateAsync(channelId, id, request, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<PipelineDto> { Data = result.Value });
    }

    // A person may only save steps they could run themselves. The platform's own content skips this: it saves
    // through the service, not through these routes.
    private async Task<Result> CheckStepPermissionsAsync(
        string channelId,
        object? graph,
        CancellationToken ct
    )
    {
        if (graph is null)
            return Result.Success();
        if (!Guid.TryParse(channelId, out Guid broadcasterId))
            return Result.Failure("Invalid channel id.", "VALIDATION_FAILED");
        if (!Guid.TryParse(_currentUser.UserId, out Guid actingUserId))
            return Result.Failure("A signed-in caller is needed.", "UNAUTHENTICATED");

        return await _permissions.CheckGraphAsync(
            broadcasterId,
            actingUserId,
            JsonSerializer.Serialize(graph),
            ct
        );
    }

    /// <summary>
    /// Real, counted blast radius for deleting this pipeline — the commands, chat triggers, timers
    /// and event responses that reference it right now. The dashboard MUST call this and render the
    /// result before letting the delete confirm proceed (S-CONSEQ).
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [RequireAction("pipelines:write")]
    [HttpGet("{id:guid}/blast-radius")]
    [ProducesResponseType<StatusResponseDto<PipelineBlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPipelineBlastRadius(
        string channelId,
        Guid id,
        CancellationToken ct
    )
    {
        Result<PipelineBlastRadiusDto> result = await _pipelineService.GetBlastRadiusAsync(
            channelId,
            id,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<PipelineBlastRadiusDto> { Data = result.Value });
    }

    /// <summary>
    /// Delete a pipeline. The dashboard confirm step calls
    /// <see cref="GetPipelineBlastRadius"/> first and shows the counted dependents before this runs.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [RequireAction("pipelines:write")]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeletePipeline(string channelId, Guid id, CancellationToken ct)
    {
        Result result = await _pipelineService.DeleteAsync(channelId, id, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>
    /// DRY-RUN a saved pipeline with sample variables (commands-pipelines.md). The real engine runs the real steps —
    /// conditions, variable math, pick-list draws and balance reads execute live — but every side-effecting action
    /// (chat, TTS, widgets, moderation, economy writes, rewards, schedules, run_code) is CAPTURED and returned rather
    /// than performed, and reports success so downstream branches are exercised. Nothing is dispatched.
    /// With <c>mode: "live"</c> the real actions run instead, as the caller (or the trigger user the request names),
    /// and the run is filed in the run history as <c>manual_live</c>. Live needs the same <c>pipelines:write</c>
    /// permission as editing, and one live run of a pipeline goes at a time: a second start is a 409.
    /// </summary>
    [RequireAction("pipelines:write")]
    [HttpPost("{id:guid}/test-run")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<TestRunResultDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> TestRunPipeline(
        string channelId,
        Guid id,
        [FromBody] PipelineTestRunRequest request,
        CancellationToken ct
    )
    {
        Result<TestRunResultDto> result = await _testRunService.RunAsync(id, request, ct);
        if (result.ErrorCode == "LIVE_RUN_IN_PROGRESS")
            return ConflictResponse(result.ErrorMessage, result.ErrorCode);
        return ResultResponse(result);
    }

    /// <summary>
    /// Validates a pipeline graph without persisting it. Returns a <see cref="PipelineValidationResult"/>
    /// so the editor can surface errors inline before the user hits Save.
    /// </summary>
    [RequireAction("pipelines:validate")]
    [HttpPost("validate")]
    [ProducesResponseType<StatusResponseDto<PipelineValidationResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ValidatePipeline(
        string channelId,
        [FromBody] PipelineGraphInput body,
        CancellationToken ct
    )
    {
        Result<PipelineValidationResult> result = await _validator.ValidatePipelineAsync(body, ct);
        return ResultResponse(result);
    }
}
