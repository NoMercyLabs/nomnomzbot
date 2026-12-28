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
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.DevPlatform.Services;
using NomNomzBot.Application.Platform.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The test-event library: every event a script may see, with its category, platform and named sample variants.
/// Gated like the code-script routes (<c>code:script:author</c> and the <c>custom_code</c> channel feature),
/// because the same people use it to test their scripts.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/test-events")]
[Authorize]
[RequireAction("code:script:author")]
[Tags("Custom Code")]
[StreamerSettings]
public class TestEventsController(
    ITestEventLibrary library,
    IFeatureService featureService,
    ICurrentTenantService tenant
) : BaseController
{
    /// <summary>The library entries, ordered by event type.</summary>
    [HttpGet]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TestEventEntryDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        string channelId = tenant.BroadcasterId?.ToString() ?? string.Empty;
        bool enabled = await featureService.IsFeatureEnabledAsync(channelId, "custom_code", ct);
        return enabled switch
        {
            true => ResultResponse(Result.Success(library.Entries())),
            false => ResultResponse(
                Result.Failure(
                    "Custom code is not enabled for this channel. Enable it on the Features page.",
                    "FEATURE_DISABLED"
                )
            ),
        };
    }
}
