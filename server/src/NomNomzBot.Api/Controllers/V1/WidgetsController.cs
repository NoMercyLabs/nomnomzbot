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
using Microsoft.Extensions.Logging.Abstractions;
using NomNomzBot.Api.Authorization;
using NomNomzBot.Api.Extensions;
using NomNomzBot.Api.Hubs.Broadcasters;
using NomNomzBot.Api.Identifiers;
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Common.Consequences;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DevPlatform.Dtos;
using NomNomzBot.Application.Widgets.Dtos;
using NomNomzBot.Application.Widgets.Services;
using NomNomzBot.Infrastructure.Content.Widgets;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Manages a channel's OBS browser-source overlay widgets (alerts, now-playing, and other overlay instances).
/// Routes are scoped to <c>{channelId}</c> and require authorization.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/channels/{channelId}/widgets")]
[Authorize]
[Tags("Widgets")]
[StreamerSettings]
public class WidgetsController : BaseController
{
    private readonly IWidgetService _widgetService;
    private readonly IConfiguration _configuration;

    private readonly ILogger<WidgetsController> _logger;

    public WidgetsController(
        IWidgetService widgetService,
        IConfiguration configuration,
        ILogger<WidgetsController>? logger = null
    )
    {
        _widgetService = widgetService;
        _configuration = configuration;
        _logger = logger ?? NullLogger<WidgetsController>.Instance;
    }

    /// <summary>
    /// Warn (never refuse) when the compiled source listens with <c>on('topic')</c> for a topic the widget's
    /// event subscriptions do not declare, since the overlay would never deliver it.
    /// </summary>
    private async Task WarnUndeclaredTopicsAsync(
        string channelId,
        string widgetId,
        string source,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> widget = await _widgetService.GetAsync(channelId, widgetId, ct);
        if (widget.IsFailure)
            return;
        List<string> undeclared = WidgetAlertRouting.UndeclaredTopics(
            source,
            widget.Value.EventSubscriptions
        );
        if (undeclared.Count > 0)
            _logger.LogWarning(
                "Widget {WidgetId} listens for topics its event subscriptions do not declare: {Topics}",
                widgetId,
                string.Join(", ", undeclared)
            );
    }

    /// <summary>
    /// Decode a widget/version/gallery route id from its wire form to the canonical guid the services parse. Owned
    /// ids are serialized to clients as 26-char ULID strings (<see cref="UlidGuidJsonConverter"/>), so
    /// <c>WidgetDetail.id</c> et al. come back as ULIDs; these route params are typed <c>string</c> and reach the
    /// service via <c>Guid.TryParse</c>, which rejects a ULID. Normalizing here (accepting ULID OR raw guid) is what
    /// makes the editor's compile/versions/rollback calls resolve instead of 404-ing. An undecodable value is passed
    /// through so the service returns its own NOT_FOUND.
    /// </summary>
    private static string Decode(string id) =>
        GuidUlidCodec.TryDecode(id, out Guid guid) ? guid.ToString() : id;

    /// <summary>
    /// Rewrites the OBS browser-source URL to the origin the operator actually reached the dashboard on, so a
    /// copied URL works in OBS instead of pointing at the bot's loopback bind (the bug where every URL read
    /// <c>http://localhost:8080</c>). The overlay host page is served by THIS API, so its public origin is the
    /// forwarded access origin — resolved identically to every OAuth <c>redirect_uri</c>
    /// (<see cref="PublicOriginExtensions.ResolvePublicOrigin"/>). An operator who deliberately fronts overlays on
    /// a different host still wins via an explicit <c>OverlayBaseUrl</c>. The widget's path + token query are kept
    /// verbatim; only the scheme+host are swapped.
    /// </summary>
    private WidgetDetail WithOverlayOrigin(WidgetDetail widget)
    {
        if (
            widget.OverlayUrl is null
            || !Uri.TryCreate(widget.OverlayUrl, UriKind.Absolute, out Uri? current)
        )
            return widget;

        return widget with
        {
            OverlayUrl = $"{ResolveOverlayOrigin()}{current.PathAndQuery}",
        };
    }

    private WidgetTokenRotationResult WithOverlayOrigin(WidgetTokenRotationResult rotation)
    {
        string origin = ResolveOverlayOrigin();
        return rotation with
        {
            PreviousUrl = WithOverlayOrigin(rotation.PreviousUrl, origin),
            NewUrl = WithOverlayOrigin(rotation.NewUrl, origin),
        };
    }

    private static string WithOverlayOrigin(string url, string origin) =>
        Uri.TryCreate(url, UriKind.Absolute, out Uri? current) switch
        {
            true => $"{origin}{current.PathAndQuery}",
            false => url,
        };

    private string ResolveOverlayOrigin()
    {
        string? explicitBase = _configuration["OverlayBaseUrl"];
        return string.IsNullOrWhiteSpace(explicitBase) switch
        {
            true => Request.ResolvePublicOrigin(_configuration),
            false => explicitBase.TrimEnd('/'),
        };
    }

    /// <summary>List a channel's overlay widgets, paginated.</summary>
    [RequireAction("widget:read")]
    [HttpGet]
    [ProducesResponseType<PaginatedResponse<WidgetDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListWidgets(
        string channelId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<WidgetDetail>> result = await _widgetService.ListAsync(
            channelId,
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        PagedList<WidgetDetail> page = result.Value;
        PagedList<WidgetDetail> withOrigin = new(
            [.. page.Items.Select(WithOverlayOrigin)],
            page.Page,
            page.PageSize,
            page.TotalCount
        );
        return GetPaginatedResponse(withOrigin, request);
    }

    /// <summary>List the starter templates offered when creating a new custom widget.</summary>
    [RequireAction("widget:read")]
    [HttpGet("templates")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<WidgetTemplate>>>(
        StatusCodes.Status200OK
    )]
    public IActionResult ListWidgetTemplates(string channelId)
    {
        IReadOnlyList<WidgetTemplate> templates = _widgetService.GetTemplates();
        return Ok(new StatusResponseDto<IReadOnlyList<WidgetTemplate>> { Data = templates });
    }

    /// <summary>
    /// The channel's required (system) overlays (widgets-overlays.md §1.2): get-or-creates every system surface
    /// and returns each with its OBS browser-source URL and live state, for the one Required overlays panel on the
    /// OBS page. Never a gallery browse/install.
    /// </summary>
    [RequireAction("widget:read")]
    [HttpGet("~/api/v{version:apiVersion}/channels/{channelId}/overlays/required")]
    [ProducesResponseType<StatusResponseDto<List<RequiredOverlay>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRequiredOverlays(string channelId, CancellationToken ct)
    {
        List<RequiredOverlay> overlays = [];

        foreach (string key in FirstPartyWidgetCatalogue.SystemSurfaceNaturalKeys)
        {
            Result<WidgetDetail> result = await _widgetService.EnsureSystemWidgetAsync(
                channelId,
                key,
                ct
            );
            if (result.IsFailure)
                return ResultResponse(result);

            overlays.Add(new(key, WithOverlayOrigin(result.Value)));
        }

        return Ok(new StatusResponseDto<List<RequiredOverlay>> { Data = overlays });
    }

    /// <summary>Get a single overlay widget's configuration.</summary>
    [RequireAction("widget:read")]
    [HttpGet("{widgetId}")]
    [ProducesResponseType<StatusResponseDto<WidgetDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWidget(
        string channelId,
        string widgetId,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> result = await _widgetService.GetAsync(
            channelId,
            Decode(widgetId),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<WidgetDetail> { Data = WithOverlayOrigin(result.Value) });
    }

    /// <summary>
    /// Get a widget's typed settings schema — the field/type/default contract the dashboard renders its generic
    /// settings form from, so a first-party widget is configured through controls rather than by editing its source.
    /// </summary>
    [RequireAction("widget:read")]
    [HttpGet("{widgetId}/settings-schema")]
    [ProducesResponseType<StatusResponseDto<WidgetSettingsSchema>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWidgetSettingsSchema(
        string channelId,
        string widgetId,
        CancellationToken ct
    )
    {
        Result<WidgetSettingsSchema> result = await _widgetService.GetSettingsSchemaAsync(
            channelId,
            Decode(widgetId),
            ct
        );
        return SchemaResponse(widgetId, result);
    }

    /// <summary>
    /// The settings schema of a project that is not saved yet, so the form in the code editor follows the code as it
    /// is typed. Nothing is stored.
    /// </summary>
    [RequireAction("widget:write")]
    [HttpPost("{widgetId}/settings-schema")]
    [ProducesResponseType<StatusResponseDto<WidgetSettingsSchema>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetDraftWidgetSettingsSchema(
        string channelId,
        string widgetId,
        [FromBody] ProjectDto project,
        CancellationToken ct
    )
    {
        Result<WidgetSettingsSchema> result = await _widgetService.GetDraftSettingsSchemaAsync(
            channelId,
            Decode(widgetId),
            project.Files,
            ct
        );
        return SchemaResponse(widgetId, result);
    }

    private IActionResult SchemaResponse(string widgetId, Result<WidgetSettingsSchema> result)
    {
        // A widget that declares no settings is an answer for the settings panel, not an error: no fields.
        if (result is { IsFailure: true, ErrorCode: "WIDGET_NO_SETTINGS_SCHEMA" })
            return Ok(
                new StatusResponseDto<WidgetSettingsSchema>
                {
                    Data = new WidgetSettingsSchema(widgetId, string.Empty, [], []),
                }
            );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<WidgetSettingsSchema> { Data = result.Value });
    }

    /// <summary>Create a new overlay widget for a channel.</summary>
    [RequireAction("widget:write")]
    [HttpPost]
    [ProducesResponseType<StatusResponseDto<WidgetDetail>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateWidget(
        string channelId,
        [FromBody] CreateWidgetRequest request,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> result = await _widgetService.CreateAsync(channelId, request, ct);
        if (result.IsFailure)
            return ResultResponse(result);

        return CreatedAtAction(
            nameof(GetWidget),
            new { channelId, widgetId = result.Value.Id },
            new StatusResponseDto<WidgetDetail>
            {
                Data = WithOverlayOrigin(result.Value),
                Message = "Widget created successfully.",
            }
        );
    }

    /// <summary>Clone a widget into a new, fully-owned custom widget (source copied in + compiled, so it is live).</summary>
    [RequireAction("widget:write")]
    [HttpPost("clone")]
    [ProducesResponseType<StatusResponseDto<WidgetDetail>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CloneWidget(
        string channelId,
        [FromBody] CloneWidgetRequest request,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> result = await _widgetService.CloneToEditAsync(channelId, request, ct);
        if (result.IsFailure)
            return ResultResponse(result);

        return CreatedAtAction(
            nameof(GetWidget),
            new { channelId, widgetId = result.Value.Id },
            new StatusResponseDto<WidgetDetail>
            {
                Data = WithOverlayOrigin(result.Value),
                Message = "Widget cloned successfully.",
            }
        );
    }

    /// <summary>Install a verified gallery widget into this channel (its source compiled into v1, immediately live).</summary>
    [RequireAction("widget:install")]
    [HttpPost("install/{galleryItemId}")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<WidgetDetail>>(StatusCodes.Status201Created)]
    public async Task<IActionResult> InstallWidget(
        string channelId,
        string galleryItemId,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> result = await _widgetService.InstallFromGalleryAsync(
            channelId,
            Decode(galleryItemId),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        return CreatedAtAction(
            nameof(GetWidget),
            new { channelId, widgetId = result.Value.Id },
            new StatusResponseDto<WidgetDetail>
            {
                Data = WithOverlayOrigin(result.Value),
                Message = "Widget installed successfully.",
            }
        );
    }

    /// <summary>
    /// Pull the linked gallery item's current source into this widget as a new compiled version — the explicit
    /// action behind <c>WidgetDetail.galleryUpdateAvailable</c>. The platform never rebuilds an installed widget
    /// on its own; this is the streamer choosing to take the update.
    /// </summary>
    [RequireAction("widget:write")]
    [HttpPost("{widgetId}/update-from-gallery")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<WidgetDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateWidgetFromGallery(
        string channelId,
        string widgetId,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> result = await _widgetService.UpdateFromGalleryAsync(
            channelId,
            Decode(widgetId),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<WidgetDetail> { Data = WithOverlayOrigin(result.Value) });
    }

    /// <summary>Update an existing overlay widget's configuration.</summary>
    [RequireAction("widget:write")]
    [HttpPut("{widgetId}")]
    [ProducesResponseType<StatusResponseDto<WidgetDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateWidget(
        string channelId,
        string widgetId,
        [FromBody] UpdateWidgetRequest request,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> result = await _widgetService.UpdateAsync(
            channelId,
            Decode(widgetId),
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<WidgetDetail> { Data = WithOverlayOrigin(result.Value) });
    }

    /// <summary>
    /// Real, counted blast radius for deleting this widget (S-CONSEQ). The dashboard MUST call this and
    /// render the result before the delete confirm can proceed.
    /// </summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [RequireAction("widget:write")]
    [HttpGet("{widgetId}/blast-radius")]
    [ProducesResponseType<StatusResponseDto<BlastRadiusDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWidgetDeleteBlastRadius(
        string channelId,
        string widgetId,
        CancellationToken ct
    )
    {
        Result<BlastRadiusDto> result = await _widgetService.GetDeleteBlastRadiusAsync(
            channelId,
            Decode(widgetId),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<BlastRadiusDto> { Data = result.Value });
    }

    /// <summary>Delete an overlay widget from a channel. The confirm step calls
    /// <see cref="GetWidgetDeleteBlastRadius"/> first and shows the counted dependents before this runs.</summary>
    [DestructiveAction(HasCountedBlastRadius = true)]
    [RequireAction("widget:write")]
    [HttpDelete("{widgetId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteWidget(
        string channelId,
        string widgetId,
        CancellationToken ct
    )
    {
        Result result = await _widgetService.DeleteAsync(channelId, Decode(widgetId), ct);
        if (result.IsFailure)
            return ResultResponse(result);
        return NoContent();
    }

    /// <summary>
    /// Compile-on-save: append the widget's next version, build it, and (on success) activate it. A failed build
    /// is a persisted <c>error</c> version — the response carries the build status either way.
    /// </summary>
    [RequireAction("widget:compile")]
    [HttpPost("{widgetId}/compile")]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [ProducesResponseType<StatusResponseDto<WidgetVersionDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CompileWidget(
        string channelId,
        string widgetId,
        [FromBody] CompileWidgetRequest request,
        CancellationToken ct
    )
    {
        Result<WidgetVersionDetail> result = await _widgetService.CompileAsync(
            channelId,
            Decode(widgetId),
            request,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        await WarnUndeclaredTopicsAsync(channelId, Decode(widgetId), request.SourceCode, ct);
        return Ok(new StatusResponseDto<WidgetVersionDetail> { Data = result.Value });
    }

    /// <summary>
    /// Load the widget's current multi-file project (its <c>src/</c> file set + manifest) for the editor to open.
    /// </summary>
    [RequireAction("widget:read")]
    [HttpGet("{widgetId}/project")]
    [ProducesResponseType<StatusResponseDto<ProjectDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWidgetProject(
        string channelId,
        string widgetId,
        CancellationToken ct
    )
    {
        Result<ProjectDto> result = await _widgetService.GetProjectAsync(
            channelId,
            Decode(widgetId),
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>
    /// The widget's active compiled build, read with the signed-in session. It answers the same bytes and content
    /// type as the anonymous overlay bundle route, but scoped by <c>{channelId}</c>, so the dashboard never puts
    /// the overlay token in a request.
    /// </summary>
    [RequireAction("widget:read")]
    [HttpGet("{widgetId}/build")]
    [ProducesResponseType(
        typeof(string),
        StatusCodes.Status200OK,
        "text/html",
        "application/javascript"
    )]
    public async Task<IActionResult> GetWidgetBuild(
        string channelId,
        string widgetId,
        CancellationToken ct
    )
    {
        Result<OverlayBundle> result = await _widgetService.GetBuildAsync(
            channelId,
            Decode(widgetId),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);

        Response.Headers.CacheControl = "private, no-cache";
        Response.Headers[OverlayBundleResponseExtensions.FrameworkHeader] = result.Value.Framework;
        return Content(result.Value.Content, result.Value.ContentType());
    }

    /// <summary>
    /// Save the widget's multi-file project (file set + manifest): the server re-builds it (the trust boundary) and,
    /// on a clean build, appends a new active version. A failed build returns the reason and persists nothing.
    /// </summary>
    [RequireAction("widget:write")]
    [HttpPut("{widgetId}/project")]
    [ProducesResponseType<StatusResponseDto<WidgetVersionDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> SaveWidgetProject(
        string channelId,
        string widgetId,
        [FromBody] ProjectDto project,
        CancellationToken ct
    )
    {
        Result<WidgetVersionDetail> result = await _widgetService.SaveProjectAsync(
            channelId,
            Decode(widgetId),
            project,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>List a widget's build/version history, newest first.</summary>
    [RequireAction("widget:version:read")]
    [HttpGet("{widgetId}/versions")]
    [ProducesResponseType<PaginatedResponse<WidgetVersionSummary>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListWidgetVersions(
        string channelId,
        string widgetId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<WidgetVersionSummary>> result = await _widgetService.ListVersionsAsync(
            channelId,
            Decode(widgetId),
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Get a single widget version in full (source + build log), for rollback/debug.</summary>
    [RequireAction("widget:version:read")]
    [HttpGet("{widgetId}/versions/{versionId}")]
    [ProducesResponseType<StatusResponseDto<WidgetVersionDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetWidgetVersion(
        string channelId,
        string widgetId,
        string versionId,
        CancellationToken ct
    )
    {
        Result<WidgetVersionDetail> result = await _widgetService.GetVersionAsync(
            channelId,
            Decode(widgetId),
            Decode(versionId),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<WidgetVersionDetail> { Data = result.Value });
    }

    /// <summary>Roll the widget's active version back to an earlier successful build (no recompile).</summary>
    [RequireAction("widget:rollback")]
    [HttpPost("{widgetId}/rollback/{versionId}")]
    [ProducesResponseType<StatusResponseDto<WidgetDetail>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RollbackWidget(
        string channelId,
        string widgetId,
        string versionId,
        CancellationToken ct
    )
    {
        Result<WidgetDetail> result = await _widgetService.RollbackAsync(
            channelId,
            Decode(widgetId),
            Decode(versionId),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(new StatusResponseDto<WidgetDetail> { Data = WithOverlayOrigin(result.Value) });
    }

    /// <summary>
    /// Mints a new overlay token for exactly THIS widget (audit B5) — every other widget's URL keeps working
    /// unchanged. The retired token stays live for a grace window; the response carries both URLs and the
    /// expiry so the dashboard can prompt the streamer to re-copy the new one into OBS before the old one stops.
    /// </summary>
    [RequireAction("widget:write")]
    [HttpPost("{widgetId}/overlay-token/rotate")]
    [ProducesResponseType<StatusResponseDto<WidgetTokenRotationResult>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RotateWidgetOverlayToken(
        string channelId,
        string widgetId,
        CancellationToken ct
    )
    {
        Result<WidgetTokenRotationResult> result = await _widgetService.RotateOverlayTokenAsync(
            channelId,
            Decode(widgetId),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return Ok(
            new StatusResponseDto<WidgetTokenRotationResult>
            {
                Data = WithOverlayOrigin(result.Value),
            }
        );
    }
}
