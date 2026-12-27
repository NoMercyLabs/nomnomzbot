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
/// The outbound Stripe boundary (monetization-billing.md §3.1) — the thin seam over the Stripe API that
/// <see cref="ISubscriptionService"/> uses for hosted checkout and the self-serve billing portal. Implementations
/// fail closed with <c>SERVICE_UNAVAILABLE</c> when Stripe is not configured (no secret key), so self-host is
/// unaffected. The inbound webhook (already wired) converges the local subscription after Stripe events.
/// </summary>
public interface IStripeGateway
{
    /// <summary>
    /// Opens a hosted Checkout for a subscription to <paramref name="priceId"/>. <paramref name="clientReferenceId"/>
    /// (the broadcaster id) rides on the session so the completion webhook can map it back. Stripe collects the
    /// customer's email + creates the customer; the page redirects to success/cancel.
    /// </summary>
    Task<Result<CheckoutSessionDto>> CreateCheckoutSessionAsync(
        string priceId,
        string clientReferenceId,
        string successUrl,
        string cancelUrl,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// A short-lived self-serve Billing Portal URL for the customer behind <paramref name="stripeSubscriptionId"/>
    /// (resolved to its customer host-side), where they manage payment method, plan, and cancellation.
    /// </summary>
    Task<Result<BillingPortalDto>> CreateBillingPortalSessionAsync(
        string stripeSubscriptionId,
        string returnUrl,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Switches the live Stripe subscription's price (the self-serve tier change, §3.1):
    /// <paramref name="prorate"/> true puts the prorated difference on the next invoice
    /// (<c>create_prorations</c>); false switches without proration, so only the new price applies from the
    /// next renewal invoice. The plan changes now either way.
    /// </summary>
    Task<Result> ChangeSubscriptionPriceAsync(
        string stripeSubscriptionId,
        string newPriceId,
        bool prorate,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Sets the subscription to end after the paid period (<paramref name="cancel"/> true), or to go on after it.
    /// A subscription that already is in that state, or that is over, is not written again: the answer says how it
    /// stands. A failure means that nothing is confirmed.
    /// </summary>
    Task<Result<StripePlanStateDto>> SetCancelAtPeriodEndAsync(
        string stripeSubscriptionId,
        bool cancel,
        CancellationToken cancellationToken = default
    );

    /// <summary>Ends the subscription now. One that is already over counts as a success.</summary>
    Task<Result<StripePlanStateDto>> CancelNowAsync(
        string stripeSubscriptionId,
        CancellationToken cancellationToken = default
    );

    /// <summary>
    /// Refunds the payment behind <paramref name="stripeInvoiceId"/> in full (platform-admin <c>billing:refund</c>,
    /// monetization-billing.md §5.3). Resolves the invoice's payment intent host-side and issues the Stripe refund;
    /// the local <c>Invoice</c> row is marked <c>Refunded</c> by the caller once this succeeds.
    /// </summary>
    Task<Result> RefundInvoiceAsync(
        string stripeInvoiceId,
        CancellationToken cancellationToken = default
    );
}
