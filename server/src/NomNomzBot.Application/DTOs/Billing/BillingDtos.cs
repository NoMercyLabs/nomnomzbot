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

using NomNomzBot.Domain.Billing;

namespace NomNomzBot.Application.DTOs.Billing;

// ── Responses (monetization-billing.md §4). Money is integer cents. ──

/// <summary>
/// A channel's subscription view. <see cref="IsGift"/> says the tier shown comes from a live gift;
/// <see cref="GiftEndsAt"/> is null for a gift with no end.
/// </summary>
public sealed record SubscriptionDto(
    Guid Id,
    Guid BroadcasterId,
    string TierKey,
    string TierDisplayName,
    string Status,
    bool CancelAtPeriodEnd,
    DateTimeOffset? CurrentPeriodEnd,
    DateTimeOffset? TrialEndsAt,
    DateTimeOffset? GracePeriodEndsAt,
    bool IsInviteOnlyGrant,
    bool AllowsCustomBotName,
    bool PrioritySupport,
    bool IsGift,
    DateTimeOffset? GiftEndsAt
);

/// <summary>One quota lever for a tier (<c>-1</c> = unlimited).</summary>
public sealed record TierLimitDto(string LimitKey, long LimitValue);

/// <summary>A public billing plan with its limits.</summary>
public sealed record TierDto(
    Guid Id,
    string Key,
    string DisplayName,
    int PriceCents,
    string Currency,
    bool AllowsCustomBotName,
    bool PrioritySupport,
    int SortOrder,
    IReadOnlyList<TierLimitDto> Limits,
    bool IsPublic = true
);

/// <summary>A tenant's effective entitlement — the single source feature-gating + quota checks read.</summary>
public sealed record EntitlementDto(
    string TierKey,
    bool AllowsCustomBotName,
    bool PrioritySupport,
    IReadOnlyDictionary<string, long> Limits
);

/// <summary>A Stripe Checkout session redirect.</summary>
public sealed record CheckoutSessionDto(string CheckoutUrl, string StripeSessionId);

/// <summary>A Stripe billing-portal redirect.</summary>
public sealed record BillingPortalDto(string PortalUrl);

/// <summary>A pre-flight quota check result (callers branch on <c>Allowed</c>, not an error).</summary>
public sealed record QuotaCheckDto(
    bool Allowed,
    string MetricKey,
    long Used,
    long Limit,
    long Remaining
);

/// <summary>Current-period usage for one metered key vs the tier limit.</summary>
public sealed record UsageMetricDto(
    string MetricKey,
    long Used,
    long Limit,
    long Remaining,
    DateTimeOffset PeriodStart,
    DateTimeOffset PeriodEnd
);

/// <summary>
/// One <c>LimitedResourceRegistry</c> entry's truthful current state (S-BUDGETS-b1) — the read-side mirror of
/// what <c>IResourceQuotaService.CheckAsync</c> would evaluate for the NEXT write. <see cref="CurrentCount"/>
/// comes from the exact same counting source enforcement uses, never a second query, so this can never disagree
/// with what a save would allow. <see cref="Class"/> is carried explicitly so a UI can never mistake a NEAR_FREE
/// abuse floor for a paid ceiling. <see cref="Limit"/> is <c>-1</c> when unlimited (every self-host
/// COST_DRIVING resource); NEAR_FREE resources are NEVER tier-scaled, so <see cref="Limit"/> always equals
/// <see cref="SafetyBaseline"/> for them, on every tenant including self-host — <see cref="SafetyBaseline"/> is
/// unused (0) for COST_DRIVING.
/// </summary>
public sealed record ResourceUsageDto(
    string LimitKey,
    ResourceClass Class,
    string DisplayName,
    long CurrentCount,
    long Limit,
    long SafetyBaseline
);

/// <summary>
/// A billing invoice view. <see cref="DunningStatus"/> is <see cref="NomNomzBot.Domain.Billing.Enums.InvoiceDunningStatus"/>
/// rendered as a string — computed by <c>Invoice.ResolveDunningStatus</c>, the single place that decides it, so
/// what this DTO shows is exactly what the rest of the system would compute for the same invoice right now.
/// </summary>
public sealed record InvoiceDto(
    Guid Id,
    string? Number,
    string Status,
    int AmountDueCents,
    int AmountPaidCents,
    string Currency,
    DateTimeOffset? PeriodStart,
    DateTimeOffset? PeriodEnd,
    DateTimeOffset IssuedAt,
    DateTimeOffset? PaidAt,
    string? HostedInvoiceUrl,
    DateTimeOffset? DueAt,
    string DunningStatus,
    int AmountRefundedCents,
    DateTimeOffset? RefundedAt
);

/// <summary>A founders badge view.</summary>
public sealed record FoundersBadgeDto(
    Guid Id,
    DateTimeOffset GrantedAt,
    bool IsActive,
    string? InviteCode
);

/// <summary>
/// An invite-code view (admin). With a tier, <see cref="GrantsMonths"/> is the gift length in months; null is
/// a forever gift.
/// </summary>
public sealed record InviteCodeDto(
    Guid Id,
    string Code,
    int MaxRedemptions,
    int RedemptionCount,
    bool GrantsFoundersBadge,
    Guid? GrantsTierId,
    string? GrantsTierKey,
    DateTimeOffset? ExpiresAt,
    int? GrantsMonths = null
);

/// <summary>The result of validating an invite code (pre-redemption).</summary>
public sealed record InviteCodeValidationDto(
    bool IsValid,
    string Code,
    bool GrantsFoundersBadge,
    string? GrantsTierKey,
    int RemainingRedemptions,
    DateTimeOffset? ExpiresAt,
    int? GrantsMonths = null
);

/// <summary>
/// The result of redeeming an invite code. <see cref="GrantedTierExpiresAt"/> is when the gifted tier ends;
/// null with a tier is a forever gift.
/// </summary>
public sealed record RedeemInviteCodeResultDto(
    bool GrantedFoundersBadge,
    string? GrantedTierKey,
    FoundersBadgeDto? FoundersBadge,
    DateTime? GrantedTierExpiresAt = null
);

/// <summary>
/// What an invite link gives, for a signed-out visitor (S-INVITE-TIER). An unknown, used-up, expired or revoked
/// code all read the same (not usable, one fixed reason, no tier), so a guesser cannot tell which codes exist.
/// Reading never spends a redemption.
/// </summary>
public sealed record PublicInviteDto(
    bool IsUsable,
    string? NotUsableReason,
    string? TierDisplayName,
    int? Months,
    bool Forever
);

// ── Requests ──

/// <summary>Start a Stripe Checkout for a tier.</summary>
public sealed record StartCheckoutRequest(string TierKey, string? SuccessUrl, string? CancelUrl);

/// <summary>
/// Change the active tier (upgrade/downgrade). The plan changes now; <c>AtPeriodEnd</c> only says that the
/// price difference is not settled, so the new price is first charged at the next renewal.
/// </summary>
public sealed record ChangeTierRequest(string TierKey, bool AtPeriodEnd);

/// <summary>Cancel the subscription (immediate or at period end).</summary>
public sealed record CancelSubscriptionRequest(bool AtPeriodEnd, string? Reason);

/// <summary>Validate or redeem an invite code by its code string.</summary>
public sealed record InviteCodeRequest(string Code);

/// <summary>Admin-grant a tier to a channel without Stripe.</summary>
public sealed record GrantTierRequest(Guid TierId, bool IsInviteOnlyGrant);

/// <summary>
/// A live gift (S-ADMIN-4b, S-GIFT-PLAN) — an entitlement grant, as read back for the admin surface. A null
/// <see cref="ExpiresAt"/> is a forever gift.
/// </summary>
public sealed record EntitlementGrantDto(
    Guid Id,
    Guid BroadcasterId,
    Guid GrantedTierId,
    string GrantedTierKey,
    string Reason,
    DateTime? ExpiresAt,
    DateTime IssuedAt,
    Guid? IssuedByAdminId
);

/// <summary>
/// The counted blast radius of comping a tenant to <c>GrantedTierKey</c> — the limit keys whose effective
/// value would actually change for THIS tenant, computed by diffing its current resolved entitlement against
/// the target tier's limits. A grant that changes nothing (the tenant is already at or above every limit the
/// target tier offers) still previews — with a zero count — so the operator sees that before issuing it.
/// </summary>
public sealed record EntitlementGrantPreviewDto(
    string CurrentTierKey,
    string GrantedTierKey,
    int ChangedLimitCount,
    IReadOnlyList<string> ChangedLimitKeys
);

/// <summary>
/// Issue a gift. <see cref="ConfirmedChangedLimitCount"/> must equal the count a fresh preview just returned
/// for this <c>(broadcasterId, tierId)</c> pair — a stale count is rejected, never silently applied. The
/// length is exactly one of: an explicit <see cref="ExpiresAt"/> in the future, a number of
/// <see cref="Months"/> from now, or <see cref="Forever"/> (no end date).
/// </summary>
public sealed record IssueEntitlementGrantRequest(
    Guid TierId,
    string Reason,
    int ConfirmedChangedLimitCount,
    DateTime? ExpiresAt = null,
    int? Months = null,
    bool Forever = false
);

/// <summary>
/// Create an invite code (admin). <see cref="GrantsMonths"/> (1 to 120) sets how long the gifted tier lasts;
/// null with a tier is a forever gift. A length needs a tier.
/// </summary>
public sealed record CreateInviteCodeRequest(
    int MaxRedemptions,
    bool GrantsFoundersBadge,
    Guid? GrantsTierId,
    DateTimeOffset? ExpiresAt,
    int? GrantsMonths = null
);

// ── Tier authoring (admin — S-ADMIN-4a) ──

/// <summary>
/// The counted blast radius of editing a tier that already has tenants on it (platform-admin.md's
/// counted-preview shape, mirrored from platform content publish). <see cref="AffectedTenantCount"/> is the
/// real, live count of tenants with an active/trialing subscription on the tier RIGHT NOW — never estimated.
/// A save must echo this count back as <c>ConfirmedAffectedTenantCount</c>; a save whose confirmed count no
/// longer matches a freshly recomputed one fails closed (<c>PREVIEW_STALE</c>), the same rule platform-content
/// publish already enforces.
/// </summary>
public sealed record TierChangePreviewDto(
    int AffectedTenantCount,
    IReadOnlyList<string> SampleChannelNames
);

/// <summary>Author a brand-new tier (admin). A new tier has zero tenants on it, so no blast-radius confirmation
/// is required to create one — only editing an IN-USE tier carries that gate.</summary>
public sealed record CreateTierRequest(
    string Key,
    string DisplayName,
    int PriceCents,
    string Currency,
    bool AllowsCustomBotName,
    bool PrioritySupport,
    bool IsPublic,
    int SortOrder,
    IReadOnlyList<TierLimitDto> Limits
);

/// <summary>
/// Edit an existing tier's price, features and limits. <see cref="ConfirmedAffectedTenantCount"/> must equal
/// the count a fresh <c>GET .../preview</c> just returned — a stale count is rejected, never silently applied.
/// </summary>
public sealed record UpdateTierRequest(
    string DisplayName,
    int PriceCents,
    string Currency,
    bool AllowsCustomBotName,
    bool PrioritySupport,
    bool IsPublic,
    int SortOrder,
    IReadOnlyList<TierLimitDto> Limits,
    int ConfirmedAffectedTenantCount
);

// ── Inbound integration (webhook → service; not an exposed request body) ──

/// <summary>A Stripe subscription event projected for the webhook handler.</summary>
public sealed record StripeSubscriptionEventDto(
    string StripeEventId,
    string EventType,
    string StripeCustomerId,
    string StripeSubscriptionId,
    string? StripePriceId,
    string Status,
    DateTimeOffset? CurrentPeriodStart,
    DateTimeOffset? CurrentPeriodEnd,
    DateTimeOffset? TrialEnd,
    bool CancelAtPeriodEnd
);

/// <summary>A Stripe invoice event projected for the webhook handler.</summary>
public sealed record StripeInvoiceEventDto(
    string StripeEventId,
    string EventType,
    string StripeInvoiceId,
    string StripeCustomerId,
    string? StripeSubscriptionId,
    string? Number,
    string Status,
    int AmountDueCents,
    int AmountPaidCents,
    string Currency,
    DateTimeOffset? PeriodStart,
    DateTimeOffset? PeriodEnd,
    DateTimeOffset IssuedAt,
    DateTimeOffset? PaidAt,
    string? HostedInvoiceUrl,
    DateTimeOffset? DueAt
);
