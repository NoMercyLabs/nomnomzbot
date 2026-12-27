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
using NomNomzBot.Api.Middleware;
using NomNomzBot.Api.Models;
using NomNomzBot.Api.RateLimiting;
using NomNomzBot.Application.Abstractions.Auth;
using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.Contracts.Billing;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Billing.Events;
using NomNomzBot.Domain.Identity;
using NomNomzBot.Domain.Platform.Interfaces;

namespace NomNomzBot.Api.Controllers.V1;

/// <summary>
/// Platform-admin billing (monetization-billing.md §5.3) — invite-code administration + manual tier/founder
/// grants + invoice refunds. Plane-C IAM gates per the §5.3 rows: reads on <c>billing:read</c>, invite
/// minting/revocation and manual grants on <c>billing:write</c>, refunds on <c>billing:refund</c> (policy
/// name = <c>IamPermission.Key</c> verbatim, audited on SaaS) — the <c>platform-billing</c> role holds all
/// three; <c>iam:manage</c> stays reserved for actual IAM administration.
/// </summary>
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin/billing")]
[PlatformPlane]
[Authorize]
[Tags("Admin")]
[EnableRateLimiting(RateLimitPolicyNames.Admin)]
public class AdminBillingController(
    IInviteCodeService invites,
    ISubscriptionService subscriptions,
    IBillingTierAdminService tiers,
    IEntitlementGrantService grants,
    IPricedUnitAdminService pricedUnits,
    ICurrentUserService currentUser,
    IEventBus eventBus
) : BaseController
{
    /// <summary>List every tier — public and internal — for the admin tier editor.</summary>
    [HttpGet("tiers")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.BillingRead)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<TierDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListTiers(CancellationToken ct) =>
        ResultResponse(await tiers.ListAllTiersAsync(ct));

    /// <summary>
    /// The counted blast radius of editing this tier — the real number of tenants on it right now. Call this
    /// before <see cref="UpdateTier"/> and echo its <c>AffectedTenantCount</c> back as
    /// <c>ConfirmedAffectedTenantCount</c>.
    /// </summary>
    [HttpGet("tiers/{tierId:guid}/preview")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.BillingRead)]
    [ProducesResponseType<StatusResponseDto<TierChangePreviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PreviewTierChange(Guid tierId, CancellationToken ct) =>
        ResultResponse(await tiers.PreviewTierChangeAsync(tierId, ct));

    /// <summary>Author a brand-new tier. Zero blast radius by construction — no confirmation required.</summary>
    [HttpPost("tiers")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> CreateTier(
        [FromBody] CreateTierRequest request,
        CancellationToken ct
    )
    {
        Result<TierDto> created = await tiers.CreateTierAsync(request, Caller(), ct);
        await PublishChangeAsync(
            created,
            "tier",
            "created",
            created.IsSuccess ? created.Value.Id : Guid.Empty,
            null,
            ct
        );
        return ResultResponse(created);
    }

    /// <summary>
    /// Edit an existing tier's price, feature flags and limits. Fails closed (<c>PREVIEW_STALE</c>, 409) if
    /// <see cref="UpdateTierRequest.ConfirmedAffectedTenantCount"/> no longer matches a freshly recomputed
    /// count of tenants on the tier.
    /// </summary>
    [HttpPut("tiers/{tierId:guid}")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> UpdateTier(
        Guid tierId,
        [FromBody] UpdateTierRequest request,
        CancellationToken ct
    )
    {
        Result<TierDto> updated = await tiers.UpdateTierAsync(tierId, request, Caller(), ct);
        await PublishChangeAsync(updated, "tier", "updated", tierId, null, ct);
        return ResultResponse(updated);
    }

    private Guid? Caller() => Guid.TryParse(currentUser.UserId, out Guid id) ? id : null;

    /// <summary>List all invite codes platform-wide, paginated.</summary>
    [HttpGet("invites")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.BillingRead)]
    [ProducesResponseType<PaginatedResponse<InviteCodeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListInvites(
        [FromQuery] PageRequestDto request,
        CancellationToken ct
    )
    {
        PaginationParams pagination = new(request.Page, request.Take, request.Sort, request.Order);
        Result<PagedList<InviteCodeDto>> result = await invites.ListInviteCodesAsync(
            pagination,
            ct
        );
        if (result.IsFailure)
            return ResultResponse(result);
        return GetPaginatedResponse(result.Value, request);
    }

    /// <summary>Mint an invite code with redemption cap, optional tier/founders-badge grant, and expiry.</summary>
    [HttpPost("invites")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [ProducesResponseType<StatusResponseDto<InviteCodeDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateInvite(
        [FromBody] CreateInviteCodeRequest request,
        CancellationToken ct
    )
    {
        Result<InviteCodeDto> created = await invites.CreateInviteCodeAsync(request, ct);
        await PublishChangeAsync(
            created,
            "invite",
            "created",
            created.IsSuccess ? created.Value.Id : Guid.Empty,
            null,
            ct
        );
        return ResultResponse(created);
    }

    /// <summary>Revoke an invite code, blocking further redemptions.</summary>
    [HttpPost("invites/{inviteCodeId:guid}/revoke")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    public async Task<IActionResult> RevokeInvite(Guid inviteCodeId, CancellationToken ct)
    {
        Result revoked = await invites.RevokeInviteCodeAsync(inviteCodeId, ct);
        await PublishChangeAsync(revoked, "invite", "revoked", inviteCodeId, null, ct);
        return ResultResponse(revoked);
    }

    /// <summary>Manually grant a channel a tier without Stripe, optionally marked as an invite-only grant.</summary>
    [HttpPost("channels/{broadcasterId:guid}/grant-tier")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> GrantTier(
        Guid broadcasterId,
        [FromBody] GrantTierRequest request,
        CancellationToken ct
    )
    {
        Result<SubscriptionDto> granted = await subscriptions.GrantTierAsync(
            broadcasterId,
            request.TierId,
            request.IsInviteOnlyGrant,
            Caller(),
            ct
        );
        await PublishChangeAsync(
            granted,
            "tier-grant",
            "granted",
            request.TierId,
            broadcasterId,
            ct
        );
        return ResultResponse(granted);
    }

    /// <summary>Grant a channel the founders badge directly.</summary>
    [HttpPost("channels/{broadcasterId:guid}/grant-founder")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> GrantFounder(Guid broadcasterId, CancellationToken ct)
    {
        Result<FoundersBadgeDto> granted = await invites.GrantFoundersBadgeAsync(
            broadcasterId,
            Caller(),
            ct
        );
        await PublishChangeAsync(granted, "founder", "granted", broadcasterId, broadcasterId, ct);
        return ResultResponse(granted);
    }

    /// <summary>Take the founders badge off a channel. The badge can be granted again later.</summary>
    [HttpPost("channels/{broadcasterId:guid}/remove-founder")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> RemoveFounder(Guid broadcasterId, CancellationToken ct)
    {
        Result removed = await invites.RemoveFoundersBadgeAsync(broadcasterId, Caller(), ct);
        await PublishChangeAsync(removed, "founder", "removed", broadcasterId, broadcasterId, ct);
        return ResultResponse(removed);
    }

    /// <summary>Every invoice for a channel, platform-wide, newest first — amounts, currency, status,
    /// issued/paid timestamps and the live dunning state.</summary>
    [HttpGet("channels/{broadcasterId:guid}/invoices")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.BillingRead)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<InvoiceDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListInvoices(Guid broadcasterId, CancellationToken ct) =>
        ResultResponse(await subscriptions.ListInvoicesForAdminAsync(broadcasterId, ct));

    /// <summary>Refund a paid invoice in full via Stripe; marks the local invoice <c>Refunded</c>, records
    /// the amount refunded, and audits the action. A second refund of an already-refunded invoice is
    /// rejected (<c>VALIDATION_FAILED</c>) rather than double-refunding.</summary>
    [HttpPost("invoices/{invoiceId:guid}/refund")]
    [Authorize(Policy = IamPermissionKeys.BillingRefund)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> RefundInvoice(Guid invoiceId, CancellationToken ct)
    {
        Result<InvoiceDto> refunded = await subscriptions.RefundInvoiceAsync(
            invoiceId,
            Caller(),
            ct
        );
        await PublishChangeAsync(refunded, "invoice", "refunded", invoiceId, null, ct);
        return ResultResponse(refunded);
    }

    /// <summary>Every LIVE comp/entitlement grant (S-ADMIN-4b) for a channel, newest first.</summary>
    [HttpGet("channels/{broadcasterId:guid}/grants")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.BillingRead)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<EntitlementGrantDto>>>(
        StatusCodes.Status200OK
    )]
    public async Task<IActionResult> ListGrants(Guid broadcasterId, CancellationToken ct) =>
        ResultResponse(await grants.ListGrantsAsync(broadcasterId, ct));

    /// <summary>
    /// The counted blast radius of comping this channel to <paramref name="tierId"/> — the limit keys that
    /// would actually change. Call this before <see cref="IssueGrant"/> and echo its
    /// <c>ChangedLimitCount</c> back as <c>ConfirmedChangedLimitCount</c>.
    /// </summary>
    [HttpGet("channels/{broadcasterId:guid}/grants/preview")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.BillingRead)]
    [ProducesResponseType<StatusResponseDto<EntitlementGrantPreviewDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> PreviewGrant(
        Guid broadcasterId,
        [FromQuery] Guid tierId,
        CancellationToken ct
    ) => ResultResponse(await grants.PreviewGrantAsync(broadcasterId, tierId, ct));

    /// <summary>
    /// Gift a channel any tier (a hidden one too) — an entitlement grant with a mandatory reason that runs for
    /// N months (<see cref="IssueEntitlementGrantRequest.Months"/>) or forever
    /// (<see cref="IssueEntitlementGrantRequest.Forever"/>); an explicit
    /// <see cref="IssueEntitlementGrantRequest.ExpiresAt"/> still works. Exactly one length is required. Fails
    /// closed (<c>PREVIEW_STALE</c>, 409) if <see cref="IssueEntitlementGrantRequest.ConfirmedChangedLimitCount"/>
    /// no longer matches a freshly recomputed diff.
    /// </summary>
    [HttpPost("channels/{broadcasterId:guid}/grants")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> IssueGrant(
        Guid broadcasterId,
        [FromBody] IssueEntitlementGrantRequest request,
        CancellationToken ct
    )
    {
        Result<EntitlementGrantDto> issued = await grants.IssueGrantAsync(
            broadcasterId,
            request,
            Caller(),
            ct
        );
        await PublishChangeAsync(
            issued,
            "grant",
            "granted",
            issued.IsSuccess ? issued.Value.Id : Guid.Empty,
            broadcasterId,
            ct
        );
        return ResultResponse(issued);
    }

    /// <summary>
    /// End a live gift now: its end date becomes this moment, so the channel's tier resolves back at once. The
    /// row stays as the record of what was given. <c>NOT_FOUND</c> when no live gift with that id belongs to
    /// the channel.
    /// </summary>
    [HttpPost("channels/{broadcasterId:guid}/grants/{grantId:guid}/end")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    [ProducesResponseType<StatusResponseDto<EntitlementGrantDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> EndGrant(
        Guid broadcasterId,
        Guid grantId,
        CancellationToken ct
    )
    {
        Result<EntitlementGrantDto> ended = await grants.EndGrantAsync(
            broadcasterId,
            grantId,
            Caller(),
            ct
        );
        await PublishChangeAsync(ended, "grant", "ended", grantId, broadcasterId, ct);
        return ResultResponse(ended);
    }

    /// <summary>
    /// Every priced unit (S-ADMIN-4d), ordered by unit key. Ships EMPTY until the owner authors a price — a
    /// unit key with no row here is UNPRICED, never reported at a fabricated zero cost.
    /// </summary>
    [HttpGet("priced-units")]
    [EnableRateLimiting(RateLimitPolicyNames.Read)]
    [Authorize(Policy = IamPermissionKeys.BillingRead)]
    [ProducesResponseType<StatusResponseDto<IReadOnlyList<PricedUnitDto>>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPricedUnits(CancellationToken ct) =>
        ResultResponse(await pricedUnits.ListPricedUnitsAsync(ct));

    /// <summary>
    /// Author (create or reprice) one usage unit's real-world price. Upsert by unit key — a key with no
    /// existing row is created, an already-priced key has its price overwritten. Always audited.
    /// </summary>
    [HttpPost("priced-units")]
    [Authorize(Policy = IamPermissionKeys.BillingWrite)]
    [EnableRateLimiting(SecuritySensitiveRateLimitPolicy.PolicyName)]
    public async Task<IActionResult> AuthorPricedUnit(
        [FromBody] AuthorPricedUnitRequest request,
        CancellationToken ct
    )
    {
        Result<PricedUnitDto> authored = await pricedUnits.AuthorPricedUnitAsync(
            request,
            Caller(),
            ct
        );
        await PublishChangeAsync(
            authored,
            "priced-unit",
            "updated",
            authored.IsSuccess ? authored.Value.Id : Guid.Empty,
            null,
            ct
        );
        return ResultResponse(authored);
    }

    /// <summary>Tells the open operator desks a change landed; a failed write changed nothing, so it says nothing.</summary>
    private async Task PublishChangeAsync(
        Result outcome,
        string area,
        string action,
        Guid subjectId,
        Guid? targetBroadcasterId,
        CancellationToken ct
    )
    {
        if (outcome.IsFailure)
            return;

        await eventBus.PublishAsync(
            new BillingChangedEvent
            {
                BroadcasterId = Guid.Empty,
                Area = area,
                Action = action,
                SubjectId = subjectId,
                TargetBroadcasterId = targetBroadcasterId,
            },
            ct
        );
    }
}
