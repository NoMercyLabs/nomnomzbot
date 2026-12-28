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
using NomNomzBot.Application.Abstractions.Templating;
using NomNomzBot.Application.Commands.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Serves the machine-readable template helper registry (S042) — the same registry
/// <c>TemplateHelperValidator</c> uses at save time — so the dashboard's template editors can offer an
/// autocomplete/insert list instead of streamers guessing at placeholder names.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/templates")]
[Authorize]
[Tags("Templates")]
[StreamerSettings]
public sealed class TemplatesController(
    ITemplateSampleRenderer sampleRenderer,
    ITemplateHelperRegistry helperRegistry,
    ICurrentUserService currentUser,
    ICurrentTenantService currentTenant
) : BaseController
{
    /// <summary>
    /// GET /api/v1/templates/helpers?context=command|eventResponse|timer&amp;eventType=channel.raid — the
    /// valid helper set for that context, optionally narrowed to one EventSub event type (S-OWN16): a
    /// helper only ever seeded by SOME events (e.g. <c>tier</c>, subscription-only) is excluded unless
    /// <paramref name="eventType"/> actually seeds it, while helpers valid for every event (channel,
    /// user identity, time, ...) are unaffected. An unknown/missing context, or an <paramref
    /// name="eventType"/> outside <see cref="EventResponsePresetCatalog.EventTypes"/>, fails honestly
    /// (400) rather than falling back to "all".
    /// </summary>
    [HttpGet("helpers")]
    // Gate 1 is pure entry, so an ungated endpoint is reachable by ANY authenticated user. The helper
    // catalogue is only useful to someone authoring templates on this channel, and every authoring
    // surface it feeds (commands, event responses, timers) already sits behind "commands:read" — so it
    // shares that key rather than inventing a parallel one.
    [RequireAction("commands:read")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TemplateHelperDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> GetHelpers(
        [FromQuery] string context,
        [FromQuery] string? eventType = null,
        CancellationToken cancellationToken = default
    )
    {
        if (!Enum.TryParse(context, ignoreCase: true, out TemplateHelperContext parsed))
            return BadRequestResponse(
                $"Unknown template context '{context}'. Valid values: "
                    + string.Join(", ", Enum.GetNames<TemplateHelperContext>())
                    + "."
            );

        if (eventType is not null && !EventResponsePresetCatalog.EventTypes.Contains(eventType))
            return BadRequestResponse(
                $"Unknown event type '{eventType}'. Valid values: "
                    + string.Join(", ", EventResponsePresetCatalog.EventTypes)
                    + "."
            );

        IReadOnlyList<TemplateHelperEntry> entries = (eventType is null) switch
        {
            true => helperRegistry.ForContext(parsed),
            false => helperRegistry.ForContext(parsed, eventType),
        };

        // The examples show the signed-in user and the current channel, not a made-up pair. Without a
        // resolved user or tenant the neutral registry samples stand.
        if (
            Guid.TryParse(currentUser.UserId, out Guid userId)
            && currentTenant.BroadcasterId is { } broadcasterId
        )
            entries = await sampleRenderer.PersonalizeAsync(
                entries,
                broadcasterId,
                userId,
                cancellationToken
            );

        IReadOnlyList<TemplateHelperDto> helpers =
        [
            .. entries.Select(entry =>
                TemplateHelperDto.FromEntry(entry) with
                {
                    TakesInput = helperRegistry.ProviderFor(entry.Key) is not null,
                }
            ),
        ];

        return Ok(new StatusResponseDto<IReadOnlyList<TemplateHelperDto>> { Data = helpers });
    }
}
