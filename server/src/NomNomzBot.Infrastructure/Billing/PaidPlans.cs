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
using NomNomzBot.Domain.Billing.Entities;
using NomNomzBot.Domain.Billing.Enums;

namespace NomNomzBot.Infrastructure.Billing;

internal static class PaidPlans
{
    /// <summary>Every plan that Stripe may still charge, of deleted channels too.</summary>
    public static IQueryable<Subscription> RunningPaidPlans(this IApplicationDbContext db) =>
        db
            .Subscriptions.IgnoreQueryFilters()
            .Where(plan =>
                plan.StripeSubscriptionId != null
                && plan.StripeSubscriptionId != ""
                && plan.Status != SubscriptionStatus.Canceled
            );
}
