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
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Federation;
using NomNomzBot.Application.DTOs.Federation;
using NomNomzBot.Domain.Identity;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// The global federation trust directory (federation-oidc.md §5) — connecting a server by code, address or pasted
/// descriptor, trust/revoke lifecycle, and key rotation. Plane-C IAM gates per the §5 rows: the list-only reads
/// carry <c>audit:read</c>, every mutation and every connect step carries <c>iam:manage</c> (policy name =
/// <c>IamPermission.Key</c> verbatim, audited on SaaS).
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/federation")]
[Authorize]
[Tags("Federation")]
public class FederationController(
    IFederationPeerService peers,
    IFederationHandshakeClient handshake,
    IFederationPeerImporter importer,
    ICurrentUserService currentUser
) : BaseController
{
    private const int MaxImportBytes = 16 * 1024;

    /// <summary>List registered federation peers, paginated, optionally filtered by trust state.</summary>
    [HttpGet("peers")]
    [Authorize(Policy = IamPermissionKeys.AuditRead)]
    [ProducesResponseType<PaginatedResponse<FederationPeerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPeers(
        [FromQuery] PageRequestDto request,
        [FromQuery] string? trustState,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<FederationPeerDto>> result = await peers.ListPeersAsync(
            pagination,
            trustState,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Fetch a single federation peer by id.</summary>
    [HttpGet("peers/{peerId:guid}")]
    [Authorize(Policy = IamPermissionKeys.AuditRead)]
    [ProducesResponseType<StatusResponseDto<FederationPeerDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPeer(Guid peerId, CancellationToken ct) =>
        ResultResponse(await peers.GetPeerAsync(peerId, ct));

    /// <summary>Register a new peer instance in the federation trust directory.</summary>
    [HttpPost("peers")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    public async Task<IActionResult> RegisterPeer(
        [FromBody] RegisterFederationPeerRequest request,
        CancellationToken ct
    ) => ResultResponse(await peers.RegisterPeerAsync(request, ct));

    /// <summary>Start connecting a server: returns the one-time code its owner types in on the other server.</summary>
    [HttpPost("handshake/start")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    [ProducesResponseType<StatusResponseDto<FederationHandshakeStarted>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> StartHandshake(CancellationToken ct) =>
        ResultResponse(await handshake.StartAsync(ct));

    /// <summary>Join with the code of the other server and store that server as pending.</summary>
    [HttpPost("handshake/join")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    [ProducesResponseType<StatusResponseDto<FederationHandshakePeer>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> JoinHandshake(
        [FromBody] JoinFederationHandshakeRequest request,
        CancellationToken ct
    ) => ResultResponse(await handshake.JoinAsync(request.UserCode, ct));

    /// <summary>Ask if the other server joined; once it did, that server is stored as pending.</summary>
    [HttpPost("handshake/poll")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    [ProducesResponseType<StatusResponseDto<FederationHandshakeProgress>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PollHandshake(
        [FromBody] FederationHandshakePollRequest request,
        CancellationToken ct
    ) => ResultResponse(await handshake.PollAsync(request.HandshakeCode, ct));

    /// <summary>Add a server by its https address or its pasted descriptor, and store it as pending.</summary>
    [HttpPost("peers/import")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    [EnableRateLimiting(RateLimitPolicyNames.WriteExpensive)]
    [RequestSizeLimit(MaxImportBytes)]
    [ProducesResponseType<StatusResponseDto<FederationHandshakePeer>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ImportPeer(
        [FromBody] ImportFederationPeerRequest request,
        CancellationToken ct
    ) => ResultResponse(await importer.ImportAsync(request, ct));

    /// <summary>Mark a registered peer as trusted, recording the acting operator.</summary>
    [HttpPost("peers/{peerId:guid}/trust")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    public async Task<IActionResult> TrustPeer(Guid peerId, CancellationToken ct)
    {
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        return ResultResponse(await peers.TrustPeerAsync(peerId, caller, ct));
    }

    /// <summary>Revoke a peer's trust with a stated reason, recording the acting operator.</summary>
    [HttpPost("peers/{peerId:guid}/revoke")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    public async Task<IActionResult> RevokePeer(
        Guid peerId,
        [FromBody] RevokeFederationPeerRequest request,
        CancellationToken ct
    )
    {
        if (!TryGetCaller(out Guid caller))
            return UnauthenticatedResponse();
        return ResultResponse(await peers.RevokePeerAsync(peerId, request, caller, ct));
    }

    /// <summary>Add a new signing key to a peer for key rotation.</summary>
    [HttpPost("peers/{peerId:guid}/keys")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    public async Task<IActionResult> AddPeerKey(
        Guid peerId,
        [FromBody] AddFederationPeerKeyRequest request,
        CancellationToken ct
    ) => ResultResponse(await peers.AddPeerKeyAsync(peerId, request, ct));

    /// <summary>Accept a new signing key that a known server sent; until then the key verifies nothing.</summary>
    [HttpPost("peers/{peerId:guid}/keys/{keyId}/accept")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    [ProducesResponseType<StatusResponseDto<FederationPeerKeyDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> AcceptPeerKey(
        Guid peerId,
        string keyId,
        CancellationToken ct
    ) => ResultResponse(await peers.AcceptPeerKeyAsync(peerId, keyId, ct));

    /// <summary>Deactivate one of a peer's signing keys by key id.</summary>
    [NotDestructive(
        "Deactivates one peer key; no rows are deleted and no entity carries a peer-key FK."
    )]
    [HttpDelete("peers/{peerId:guid}/keys/{keyId}")]
    [Authorize(Policy = IamPermissionKeys.IamManage)]
    public async Task<IActionResult> DeactivatePeerKey(
        Guid peerId,
        string keyId,
        CancellationToken ct
    ) => ResultResponse(await peers.DeactivatePeerKeyAsync(peerId, keyId, ct));

    private bool TryGetCaller(out Guid caller) => Guid.TryParse(currentUser.UserId, out caller);
}
