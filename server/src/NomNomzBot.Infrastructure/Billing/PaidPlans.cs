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

using Microsoft.EntityFrameworkCore;
using NomNomzBot.Application.Abstractions.Persistence;
using NomNomzBot.Application.DTOs.Billing;
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>
/// The plans that have a subscription at Stripe. Such a row says <see cref="SubscriptionStatus.Canceled"/> only
/// after Stripe said so, in an answer or in an event: that is why the channel purge can trust it.
/// </summary>
internal static class PaidPlans
{
    /// <summary>Every plan that ever had a Stripe subscription, of deleted channels too.</summary>
    public static IQueryable<Subscription> StripePlans(this IApplicationDbContext db) =>
        db
            .Subscriptions.IgnoreQueryFilters()
            .Where(plan => plan.StripeSubscriptionId != null && plan.StripeSubscriptionId != "");

    /// <summary>Every plan that Stripe did not end yet, of deleted channels too.</summary>
    public static IQueryable<Subscription> RunningPaidPlans(this IApplicationDbContext db) =>
        db.StripePlans().Where(plan => plan.Status != SubscriptionStatus.Canceled);

    /// <summary>Takes over what Stripe says about the end of this plan.</summary>
    public static void Follow(this Subscription plan, StripePlanStateDto stripe, DateTime now)
    {
        if (stripe.HasEnded)
        {
            plan.End(now);
            return;
        }

        plan.CancelAtPeriodEnd = stripe.CancelAtPeriodEnd;
        plan.CurrentPeriodEnd = stripe.EndsAt?.UtcDateTime ?? plan.CurrentPeriodEnd;
    }

    /// <summary>The plan is over: nothing is left to cancel or to keep.</summary>
    public static void End(this Subscription plan, DateTime now)
    {
        if (plan.Status != SubscriptionStatus.Canceled)
            plan.CanceledAt = now;
        plan.Status = SubscriptionStatus.Canceled;
        plan.CancelAtPeriodEnd = false;
        plan.GracePeriodEndsAt = null;
    }

    /// <summary>Nobody pays for this plan at Stripe: a grant, or a plan whose Stripe side is over.</summary>
    public static bool IsLocal(this Subscription plan) =>
        string.IsNullOrWhiteSpace(plan.StripeSubscriptionId);
}
