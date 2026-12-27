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

using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;

namespace NomNomzBot.Infrastructure.Billing;

/// <summary>
/// The one rule for a plan that counts (<see cref="Subscription"/>): it runs, or its payment failed and the grace
/// date is not over. A plan that is set to end stops counting on its end date.
/// </summary>
internal static class LiveSubscriptions
{
    public static IQueryable<Subscription> WhereLive(
        this IQueryable<Subscription> plans,
        DateTime now
    ) =>
        plans.Where(s =>
            s.DeletedAt == null
            && (
                s.Status == SubscriptionStatus.Active
                || s.Status == SubscriptionStatus.Trialing
                || (s.Status == SubscriptionStatus.PastDue && s.GracePeriodEndsAt > now)
            )
            && (!s.CancelAtPeriodEnd || s.CurrentPeriodEnd == null || s.CurrentPeriodEnd > now)
        );
}
