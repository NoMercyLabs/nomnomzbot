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
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Gdpr;
using NomNomzBot.Application.Services;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The self-service GDPR my-data plane (gdpr-crypto.md §5.1). Gate-1 only: any authenticated principal,
/// and the subject is ALWAYS the JWT <c>sub</c> — never read from the request body or route — so a caller
/// can only ever act on their own data. Erasing ANOTHER subject is a controller action on the audited
/// <c>ComplianceController</c> plane, never here.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/gdpr")]
[Authorize]
[Tags("GDPR")]
public class GdprController : BaseController
{
    private const string SelfService = "self_service";

    private readonly IErasureService _erasure;
    private readonly IConsentService _consents;
    private readonly ICurrentUserService _currentUser;
    private readonly ICurrentTenantService _currentTenant;

    public GdprController(
        IErasureService erasure,
        IConsentService consents,
        ICurrentUserService currentUser,
        ICurrentTenantService currentTenant
    )
    {
        _erasure = erasure;
        _consents = consents;
        _currentUser = currentUser;
        _currentTenant = currentTenant;
    }

    /// <summary>The authenticated subject (JWT <c>sub</c>) — the only identity this plane operates on.</summary>
    private bool TryGetCaller(out Guid callerId) =>
        Guid.TryParse(_currentUser.UserId, out callerId);

    /// <summary>Export the caller's personal data as a machine-readable JSON document (right of access).</summary>
    [HttpGet("export")]
    [ProducesResponseType<StatusResponseDto<DataExportDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportData(CancellationToken ct)
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result<DataExportDto> result = await _erasure.RequestExportAsync(
            new(callerId, _currentTenant.BroadcasterId, SelfService),
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>
    /// Counted preview of what erasure would destroy for the caller (S-CONSEQ) — real row counts, read-only.
    /// The confirm surface renders this BEFORE the irreversible erasure; an empty category list is the genuine
    /// "nothing would be destroyed" answer, never a lookup that failed.
    /// </summary>
    [HttpGet("erasure/preview")]
    [ProducesResponseType<StatusResponseDto<ErasurePreviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PreviewErasure(CancellationToken ct)
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result<ErasurePreviewDto> result = await _erasure.PreviewErasureAsync(
            new(callerId, _currentTenant.BroadcasterId),
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Request erasure of the caller's own data (right to be forgotten). Irreversible.</summary>
    [HttpPost("erasure")]
    [DestructiveAction(HasCountedBlastRadius = true)]
    [ProducesResponseType<StatusResponseDto<ErasureRequestDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestErasure(
        [FromBody] RequestErasureRequest? request,
        CancellationToken ct
    )
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        // Subject + requester are forced to the caller; tenant context comes from the JWT — only the
        // requested scope is honored from the body.
        Result<ErasureRequestDto> result = await _erasure.RequestErasureAsync(
            new(
                callerId,
                _currentTenant.BroadcasterId,
                SelfService,
                request?.Scope ?? "deployment"
            ),
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Opt out of legitimate-interest processing (marketing / leaderboards / analytics).</summary>
    [HttpPost("opt-out")]
    [ProducesResponseType<StatusResponseDto<ErasureRequestDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestOptOut(
        [FromQuery] bool everyChannel,
        CancellationToken ct
    )
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result<ErasureRequestDto> result = await _erasure.RequestOptOutAsync(
            new(callerId, ReachOf(everyChannel), SelfService),
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>The caller's own opt-outs, for this channel and for every channel.</summary>
    [HttpGet("opt-out")]
    [ProducesResponseType<StatusResponseDto<PrivacyOptOutStateDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetOptOutState(CancellationToken ct)
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result<PrivacyOptOutStateDto> result = await _erasure.GetOptOutStateAsync(
            callerId,
            _currentTenant.BroadcasterId,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Opt back in, in the same reach as the opt-out being undone.</summary>
    [NotDestructive(
        "Lifts the caller's own privacy opt-out flags; the only row it removes is the one that opt-out created."
    )]
    [HttpDelete("opt-out")]
    public async Task<IActionResult> OptBackIn([FromQuery] bool everyChannel, CancellationToken ct)
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result result = await _erasure.RequestOptBackInAsync(
            new(callerId, ReachOf(everyChannel), SelfService),
            ct
        );
        return ResultResponse(result);
    }

    // No channel means every channel; the request header alone cannot say that, it always names one.
    private Guid? ReachOf(bool everyChannel) =>
        everyChannel switch
        {
            true => null,
            false => _currentTenant.BroadcasterId,
        };

    /// <summary>List the caller's own GDPR requests, newest first.</summary>
    [HttpGet("requests")]
    [ProducesResponseType<PaginatedResponse<ErasureRequestDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListRequests(
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<ErasureRequestDto>> result = await _erasure.ListRequestsAsync(
            pagination,
            new(callerId, BroadcasterId: null),
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Read one of the caller's own GDPR requests. A foreign request reads as not found.</summary>
    [HttpGet("requests/{id:guid}")]
    [ProducesResponseType<StatusResponseDto<ErasureRequestDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRequest(Guid id, CancellationToken ct)
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result<ErasureRequestDto> result = await _erasure.GetRequestAsync(id, ct);
        if (result.IsFailure)
            return ResultResponse(result);
        // Existence of another subject's request is itself personal data — a foreign id 404s, never 403s.
        if (result.Value.SubjectUserId != callerId)
            return NotFoundResponse("The request was not found.");
        return ResultResponse(result);
    }

    /// <summary>List the caller's own consent ledger (every channel + platform-wide rows).</summary>
    [HttpGet("consents")]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<ConsentRecordDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListConsents(CancellationToken ct)
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result<IReadOnlyList<ConsentRecordDto>> result = await _consents.ListForSubjectAsync(
            callerId,
            broadcasterId: null,
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Grant a consent for the caller themselves (subject forced to the JWT <c>sub</c>).</summary>
    [HttpPost("consents")]
    [ProducesResponseType<StatusResponseDto<ConsentRecordDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GrantConsent(
        [FromBody] GrantConsentRequest request,
        CancellationToken ct
    )
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result<ConsentRecordDto> result = await _consents.GrantAsync(
            request with
            {
                SubjectUserId = callerId,
            },
            ct
        );
        return ResultResponse(result);
    }

    /// <summary>Withdraw one of the caller's own consents (optionally scoped to a channel).</summary>
    [NotDestructive(
        "Writes a withdrawal tombstone on one ConsentRecord; the row survives, is still listed, and the consent can be re-granted."
    )]
    [HttpDelete("consents/{consentType}")]
    [ProducesResponseType<StatusResponseDto<object>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> WithdrawConsent(
        string consentType,
        [FromQuery] Guid? broadcasterId,
        CancellationToken ct
    )
    {
        if (!TryGetCaller(out Guid callerId))
            return UnauthenticatedResponse();
        Result result = await _consents.WithdrawAsync(callerId, broadcasterId, consentType, ct);
        return ResultResponse(result);
    }
}
