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
using NomNomzBot.Application.Abstractions.Platform;
using NomNomzBot.Domain.Identity;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The feature-flag admin write surface (rollout-updates §5) — Plane C, gated on the
/// <c>featureflag:write</c> IAM permission (stream-admin.md §5 platform rows; the policy name is the
/// <c>IamPermission.Key</c> verbatim, audited per check on SaaS). Drives staged rollout: set the global
/// definition + ramp, and set/clear per-tenant overrides (internal/beta opt-in, per-channel kill-switch).
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/feature-flags")]
[PlatformPlane]
[Authorize(Policy = IamPermissionKeys.FeatureFlagWrite)]
[Tags("Feature Flags")]
[EnableRateLimiting(RateLimitPolicyNames.Admin)]
public class FeatureFlagAdminController(
    IFeatureFlagAdminService flags,
    ICurrentUserService currentUser
) : BaseController
{
    /// <summary>List all feature-flag definitions.</summary>
    [HttpGet]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<FeatureFlagDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> List(CancellationToken ct) =>
        ResultResponse(await flags.ListAsync(ct));

    /// <summary>Create or update a feature flag's global definition and rollout ramp.</summary>
    [HttpPut]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    [ProducesResponseType<StatusResponseDto<FeatureFlagDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetFlag(
        [FromBody] SetFeatureFlagRequest request,
        CancellationToken ct
    ) => ResultResponse(await flags.SetFlagAsync(request, Caller(), ct));

    /// <summary>Every per-channel override on every flag — the console's read-back of what is forced where.</summary>
    [HttpGet("overrides")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<FeatureFlagOverrideDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListOverrides(CancellationToken ct) =>
        ResultResponse(await flags.ListOverridesAsync(ct));

    /// <summary>Set a per-channel override for a feature flag (beta opt-in or kill-switch); returns it read back.</summary>
    [HttpPut("{flagKey}/overrides/{broadcasterId:guid}")]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    [ProducesResponseType<StatusResponseDto<FeatureFlagOverrideDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SetOverride(
        string flagKey,
        Guid broadcasterId,
        [FromBody] SetFeatureFlagOverrideRequest request,
        CancellationToken ct
    ) =>
        ResultResponse(await flags.SetOverrideAsync(flagKey, broadcasterId, request, Caller(), ct));

    /// <summary>
    /// Count the active channels a flag change turns on or off, before it is saved. The query holds the whole new
    /// definition; without `isEnabledGlobally` it counts a flip of the global toggle.
    /// </summary>
    [HttpGet("{flagKey}/blast-radius")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [ProducesResponseType<StatusResponseDto<FeatureFlagBlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PreviewGlobalToggle(
        string flagKey,
        [FromQuery] bool? isEnabledGlobally,
        [FromQuery] int? rolloutPercentage,
        [FromQuery] string? minTierKey,
        [FromQuery] string? requiresConsent,
        [FromQuery] string? deploymentMode,
        CancellationToken ct
    )
    {
        SetFeatureFlagRequest? proposed = isEnabledGlobally switch
        {
            { } enabled => new(
                flagKey,
                Description: null,
                enabled,
                rolloutPercentage ?? 100,
                minTierKey,
                requiresConsent,
                deploymentMode
            ),
            null => null,
        };
        return ResultResponse(await flags.PreviewGlobalToggleAsync(flagKey, proposed, ct));
    }

    /// <summary>Clear a channel's feature-flag override, returning it to the global ramp.</summary>
    [NotDestructive(
        "Deletes one FeatureFlagOverride row; no entity carries a FeatureFlagOverrideId FK and the flag falls back to its default."
    )]
    [HttpDelete("{flagKey}/overrides/{broadcasterId:guid}")]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> RemoveOverride(
        string flagKey,
        Guid broadcasterId,
        CancellationToken ct
    ) => ResultResponse(await flags.RemoveOverrideAsync(flagKey, broadcasterId, Caller(), ct));

    private Guid? Caller() => Guid.TryParse(currentUser.UserId, out Guid id) ? id : null;
}
