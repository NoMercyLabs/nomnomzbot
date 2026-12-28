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
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.CustomCode;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.Platform.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Custom-code authoring (custom-code.md §5) — management plane, Editor floor, Critical tier
/// (<c>code:script:author</c>, also grantable to a named user). Tenant is resolved from the authenticated
/// principal (not the route — IDOR fix). The whole controller is gated behind the <c>custom_code</c> channel
/// feature; the broadcaster enables it on the Features page. No endpoint runs a script — execution is
/// the <c>run_code</c> pipeline action.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/code-scripts")]
[Authorize]
[RequireAction("code:script:author")]
[Tags("Custom Code")]
[StreamerSettings]
public class CodeScriptsController(
    ICodeScriptService scripts,
    ILibraryRebuildService libraryRebuilds,
    IScriptTestRunService testRuns,
    ITriggerSampleCatalog triggerSamples,
    IFeatureService featureService,
    ICurrentTenantService tenant
) : BaseController
{
    /// <summary>List the channel's code scripts, paginated (feature-gated like all script routes).</summary>
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<CodeScriptSummaryDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery] PageRequestDto request, CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        if (gate.IsFailure)
            return ResultResponse(gate);
        Result<PagedList<CodeScriptSummaryDto>> result = await scripts.ListAsync(
            new(request.Page, request.Take, request.Sort, request.Order),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Read a single code script by id.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<StatusResponseDto<CodeScriptDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.GetAsync(id, ct)),
        };
    }

    /// <summary>Create a new code script for the channel.</summary>
    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateCodeScriptRequest request,
        CancellationToken ct
    )
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.CreateAsync(request, ct)),
        };
    }

    /// <summary>
    /// Add a new source version to a code script. Publishing a library builds everything that uses it again.
    /// </summary>
    [HttpPost("{id:guid}/versions")]
    [ProducesResponseType<StatusResponseDto<CodeScriptVersionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateVersion(
        Guid id,
        [FromBody] CreateCodeScriptVersionRequest request,
        CancellationToken ct
    )
    {
        Result gate = await FeatureGateAsync(ct);
        if (gate.IsFailure)
            return ResultResponse(gate);
        Result<CodeScriptVersionDto> created = await scripts.CreateVersionAsync(id, request, ct);
        return (created.IsFailure || created.Value.PublishedAt is null) switch
        {
            true => ResultResponse(created),
            false => ResultResponse(await WithRebuiltAsync(created.Value, ct)),
        };
    }

    /// <summary>Load a script's current multi-file project (its <c>src/</c> file set + manifest) for the editor.</summary>
    [HttpGet("{id:guid}/project")]
    [ProducesResponseType<StatusResponseDto<ProjectDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProject(Guid id, CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.GetProjectAsync(id, ct)),
        };
    }

    /// <summary>
    /// The channel's published libraries with their files, so the editor types <c>import ... from '@lib/&lt;slug&gt;'</c>.
    /// </summary>
    [HttpGet("libraries")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ScriptLibraryDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListLibraries(CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.ListLibrariesAsync(ct)),
        };
    }

    /// <summary>
    /// Save a script's multi-file project (file set + manifest): validate + compile the entry, then append and
    /// publish a new version on success. A validation or compile failure returns the reason and persists nothing.
    /// Saving a library builds every script and widget that uses it again; <c>rebuilt</c> names each one.
    /// </summary>
    [HttpPut("{id:guid}/project")]
    [ProducesResponseType<StatusResponseDto<CodeScriptVersionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveProject(
        Guid id,
        [FromBody] ProjectDto project,
        CancellationToken ct
    )
    {
        Result gate = await FeatureGateAsync(ct);
        if (gate.IsFailure)
            return ResultResponse(gate);
        Result<CodeScriptVersionDto> saved = await scripts.SaveProjectAsync(id, project, ct);
        return saved.IsFailure switch
        {
            true => ResultResponse(saved),
            false => ResultResponse(await WithRebuiltAsync(saved.Value, ct)),
        };
    }

    /// <summary>List a code script's versions, paginated.</summary>
    [HttpGet("{id:guid}/versions")]
    [ProducesResponseType<PaginatedResponse<CodeScriptVersionDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListVersions(
        Guid id,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        Result gate = await FeatureGateAsync(ct);
        if (gate.IsFailure)
            return ResultResponse(gate);
        Result<PagedList<CodeScriptVersionDto>> result = await scripts.ListVersionsAsync(
            id,
            new(request.Page, request.Take, request.Sort, request.Order),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>
    /// Delete one saved version (S-OWN06 — remove versions from the history list). Soft-deleted, like every
    /// other destructible row; the currently published version can't be deleted (publish a different one first).
    /// </summary>
    [NotDestructive(
        "No entity holds a real FK to CodeScriptVersion.Id besides the script's own CurrentVersionId, and "
            + "DeleteVersionAsync already refuses to delete the currently-published version — nothing breaks "
            + "structurally when a non-published version is deleted."
    )]
    [HttpDelete("{id:guid}/versions/{versionId:guid}")]
    public async Task<IActionResult> DeleteVersion(Guid id, Guid versionId, CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.DeleteVersionAsync(id, versionId, ct)),
        };
    }

    /// <summary>
    /// Publish a specific version as the script's live version (the one run_code executes). Publishing a library
    /// builds every script and widget that uses it again; <c>rebuilt</c> names each one.
    /// </summary>
    [HttpPost("{id:guid}/versions/{versionId:guid}/publish")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<CodeScriptDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Publish(Guid id, Guid versionId, CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        if (gate.IsFailure)
            return ResultResponse(gate);
        Result<CodeScriptDetailDto> published = await scripts.PublishVersionAsync(
            id,
            versionId,
            ct
        );
        if (published.IsFailure)
            return ResultResponse(published);
        IReadOnlyList<LibraryRebuildDto> rebuilt = await libraryRebuilds.RebuildUsersAsync(id, ct);
        return ResultResponse(Result.Success(published.Value with { Rebuilt = rebuilt }));
    }

    private async Task<Result<CodeScriptVersionDto>> WithRebuiltAsync(
        CodeScriptVersionDto published,
        CancellationToken ct
    )
    {
        IReadOnlyList<LibraryRebuildDto> rebuilt = await libraryRebuilds.RebuildUsersAsync(
            published.CodeScriptId,
            ct
        );
        return Result.Success(published with { Rebuilt = rebuilt });
    }

    /// <summary>
    /// DRY-RUN the script's current version with sample inputs (custom-code.md §6). The real sandbox runs the real
    /// logic, but every outward/mutating effect (chat, TTS, widgets, storage writes, rewards, schedules, …) is
    /// CAPTURED and returned instead of performed; reads run live. Leaves no trace — no state, no chat, no quota.
    /// </summary>
    [HttpPost("{id:guid}/test-run")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<TestRunResultDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TestRun(
        Guid id,
        [FromBody] ScriptTestRunRequest request,
        CancellationToken ct
    )
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await testRuns.RunAsync(id, request, ct)),
        };
    }

    /// <summary>The trigger samples a test run can fire (<c>trigger</c> on the test-run body), sorted by response key.</summary>
    [HttpGet("test-triggers")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TestTriggerDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListTestTriggers(CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        if (gate.IsFailure)
            return ResultResponse(gate);
        IReadOnlyList<TestTriggerDto> triggers =
        [
            .. triggerSamples
                .List()
                .Select(sample => new TestTriggerDto(
                    sample.Id,
                    sample.ResponseKey,
                    sample.UserDisplayName,
                    sample.Variables
                )),
        ];
        return ResultResponse(Result.Success(triggers));
    }

    /// <summary>
    /// Save the values of the script's generated settings form. Each key must be a field the published version
    /// declares and each value must fit its field; a value that does not is a 400 and nothing is stored. Returns the
    /// script with its fields and the saved values.
    /// </summary>
    [HttpPut("{id:guid}/settings")]
    [ProducesResponseType<StatusResponseDto<CodeScriptDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveSettings(
        Guid id,
        [FromBody] SaveCodeScriptSettingsRequest request,
        CancellationToken ct
    )
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.SaveSettingsAsync(id, request.Values, ct)),
        };
    }

    /// <summary>Rename a code script or library. The id stays; a name another script holds is a 409.</summary>
    [HttpPatch("{id:guid}/name")]
    [ProducesResponseType<StatusResponseDto<CodeScriptDetailDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Rename(
        Guid id,
        [FromBody] RenameCodeScriptRequest request,
        CancellationToken ct
    )
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.RenameAsync(id, request.Name, ct)),
        };
    }

    /// <summary>Enable or disable a code script.</summary>
    [HttpPatch("{id:guid}/enabled")]
    public async Task<IActionResult> SetEnabled(
        Guid id,
        [FromBody] SetCodeScriptEnabledRequest request,
        CancellationToken ct
    )
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.SetEnabledAsync(id, request.IsEnabled, ct)),
        };
    }

    /// <summary>
    /// Real, counted blast radius for deleting this code script (S-CONSEQ). The dashboard MUST call this and render the
    /// result before the confirm can proceed.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpGet("{id:guid}/blast-radius")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDeleteBlastRadius(Guid id, CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.GetDeleteBlastRadiusAsync(id, ct)),
        };
    }

    /// <summary>Delete a code script. The confirm step calls <see cref="GetDeleteBlastRadius"/> first and
    /// shows the counted dependents before this runs.</summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.DeleteAsync(id, ct)),
        };
    }

    /// <summary>Whether the channel's plan includes code scripts, so the page can say so before a save.</summary>
    [HttpGet("plan")]
    [ProducesResponseType<StatusResponseDto<ScriptPlanDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPlan(CancellationToken ct)
    {
        Result gate = await FeatureGateAsync(ct);
        return gate.IsFailure switch
        {
            true => ResultResponse(gate),
            false => ResultResponse(await scripts.GetPlanAsync(ct)),
        };
    }

    private async Task<Result> FeatureGateAsync(CancellationToken ct)
    {
        string channelId = tenant.BroadcasterId?.ToString() ?? string.Empty;
        bool enabled = await featureService.IsFeatureEnabledAsync(channelId, "custom_code", ct);
        return enabled switch
        {
            true => Result.Success(),
            false => Result.Failure(
                "Custom code is not enabled for this channel. Enable it on the Features page.",
                "FEATURE_DISABLED"
            ),
        };
    }
}
