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

using NomNomzBot.Application.Common.Models;
using NomNomzBot.Application.DTOs.Billing;

namespace NomNomzBot.Application.Contracts.Billing;

/// <summary>
/// Subscription lifecycle (monetization-billing.md §3.1). Reads + the invite/admin grant + the inbound Stripe
/// webhook appliers are local; the outbound Stripe operations (checkout, portal, tier change) flow through the
/// Stripe gateway.
/// </summary>
public interface ISubscriptionService
{
    /// <summary>The channel's subscription, or a synthesized free-tier view when none exists / self-host.</summary>
    Task<Result<SubscriptionDto>> GetSubscriptionAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>Paginated invoice history (newest first); self-host returns an empty page.</summary>
    Task<Result<PagedList<InvoiceDto>>> ListInvoicesAsync(
        Guid broadcasterId,
        PaginationParams pagination,
        CancellationToken ct = default
    );

    /// <summary>
    /// Begins a Stripe Checkout for a target tier (SaaS only); the webhook activates it.
    /// <paramref name="publicOrigin"/> is the caller-resolved public origin (deployment-distribution §6,
    /// <c>PublicOriginExtensions.ResolvePublicOrigin</c>) used to build the default success/cancel return
    /// URLs when <see cref="StartCheckoutRequest.SuccessUrl"/>/<see cref="StartCheckoutRequest.CancelUrl"/>
    /// are not supplied; falls back to the configured <c>App:BaseUrl</c> when omitted.
    /// </summary>
    Task<Result<CheckoutSessionDto>> StartCheckoutAsync(
        Guid broadcasterId,
        StartCheckoutRequest request,
        string? publicOrigin = null,
        CancellationToken ct = default
    );

    /// <summary>Switches tier (Stripe proration or scheduled at period end); SaaS only.</summary>
    Task<Result<SubscriptionDto>> ChangeTierAsync(
        Guid broadcasterId,
        ChangeTierRequest request,
        CancellationToken ct = default
    );

    /// <summary>Cancels immediately or at period end; publishes <c>SubscriptionCanceledEvent</c>.</summary>
    Task<Result<SubscriptionDto>> CancelAsync(
        Guid broadcasterId,
        CancelSubscriptionRequest request,
        CancellationToken ct = default
    );

    /// <summary>Reverses a pending at-period-end cancellation. VALIDATION_FAILED if not pending-cancel.</summary>
    Task<Result<SubscriptionDto>> ResumeAsync(Guid broadcasterId, CancellationToken ct = default);

    /// <summary>
    /// A short-lived Stripe Billing Portal URL for self-serve management; SaaS only.
    /// <paramref name="publicOrigin"/> is the caller-resolved public origin (deployment-distribution §6,
    /// <c>PublicOriginExtensions.ResolvePublicOrigin</c>) used to build the portal's return URL; falls back
    /// to the configured <c>App:BaseUrl</c> when omitted.
    /// </summary>
    Task<Result<BillingPortalDto>> CreateBillingPortalSessionAsync(
        Guid broadcasterId,
        string? publicOrigin = null,
        CancellationToken ct = default
    );

    /// <summary>Applies an inbound, signature-verified Stripe subscription event (upsert + status/tier events).</summary>
    Task<Result> ApplyStripeSubscriptionEventAsync(
        StripeSubscriptionEventDto stripeEvent,
        CancellationToken ct = default
    );

    /// <summary>Applies an inbound, signature-verified Stripe invoice event (upsert + payment event).</summary>
    Task<Result> ApplyStripeInvoiceEventAsync(
        StripeInvoiceEventDto stripeEvent,
        CancellationToken ct = default
    );

    /// <summary>Assigns a tier WITHOUT Stripe (invite/admin grant); publishes <c>SubscriptionTierChangedEvent</c>.</summary>
    Task<Result<SubscriptionDto>> GrantTierAsync(
        Guid broadcasterId,
        Guid tierId,
        bool isInviteOnlyGrant,
        Guid? actorUserId,
        CancellationToken ct = default
    );

    // ── Platform-admin (Plane-C, billing:refund / billing:read) ──

    /// <summary>
    /// Every invoice for a tenant, platform-wide (not scoped to the caller's own channel), newest first.
    /// NOT_FOUND on an unknown channel.
    /// </summary>
    Task<Result<IReadOnlyList<InvoiceDto>>> ListInvoicesForAdminAsync(
        Guid broadcasterId,
        CancellationToken ct = default
    );

    /// <summary>
    /// Refunds a paid invoice in full via Stripe and marks it <c>Refunded</c> locally, recording the amount
    /// refunded and writing an <c>IamAuditLog</c> row attributed to <paramref name="actorAdminId"/>; publishes
    /// <c>InvoiceRefundedEvent</c>. NOT_FOUND on an unknown invoice; VALIDATION_FAILED when it carries no
    /// Stripe invoice id (self-host / manually-granted tiers never have Stripe invoices) or is not
    /// <c>Paid</c> — which also rejects a second refund of the same invoice, since the first already flipped
    /// it to <c>Refunded</c>.
    /// </summary>
    Task<Result<InvoiceDto>> RefundInvoiceAsync(
        Guid invoiceId,
        Guid? actorAdminId = null,
        CancellationToken ct = default
    );
}
