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

using NomNomzBot.Domain.Billing.Enums;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>Stripe's status words in our own states.</summary>
internal static class StripePlanStatus
{
    // incomplete_expired: the first payment never came, and Stripe never bills it.
    // unpaid is not an end: Stripe keeps the subscription and its invoices, and one payment makes it active again.
    public static SubscriptionStatus Parse(string status) =>
        status.ToLowerInvariant() switch
        {
            "active" => SubscriptionStatus.Active,
            "trialing" => SubscriptionStatus.Trialing,
            "past_due" => SubscriptionStatus.PastDue,
            "canceled" or "incomplete_expired" => SubscriptionStatus.Canceled,
            _ => SubscriptionStatus.Incomplete,
        };

    public static bool HasEnded(string status) => Parse(status) == SubscriptionStatus.Canceled;
}
